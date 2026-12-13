using APRSlocus.Core.Settings;

namespace APRSlocusStation.Services;

public sealed class AudioLevelEventArgs : EventArgs
{
    public double Level { get; init; }
    public double Peak { get; init; }
    public bool Synced { get; init; }
    public int Frames { get; init; }
    public int BadFrames { get; init; }
}

public sealed class SpectrumEventArgs : EventArgs
{
    public required float[] Db { get; init; }
    public int SampleRate { get; init; }
    public double Level { get; init; }
}

/// <summary>
/// 内置声卡 AFSK 1200 软 TNC（WASAPI 采集 + NAudio 播放）。
/// 支持设备自由选择、48k→22.05k 流式重采样、PTT（串口 RTS/DTR 或 VOX）。
/// </summary>
public sealed class AudioTncService : IDisposable
{
    private readonly object _sync = new();
    private NAudio.CoreAudioApi.WasapiCapture? _capture;
    private NAudio.Wave.WaveOutEvent? _player;
    private APRSlocus.Core.Modem.AfskDemodulator? _demod;
    private APRSlocus.Core.Modem.PcmResampler? _resampler;
    private APRSlocus.Core.Modem.AfskModulator? _modulator;
    private APRSlocus.Core.Modem.DtmfDetector? _dtmf;
    private int _channels = 1;
    private bool _isFloat;
    private int _bitsPerSample = 16;
    private float[] _mono = Array.Empty<float>();
    private float[] _resampled = Array.Empty<float>();
    private float[] _specRing = new float[8192];
    private int _specPos;
    private DateTime _lastSpectrum = DateTime.MinValue;
    private AppSettings _settings = new();
    private bool _running;

    public event EventHandler<string>? LineReceived;
    public event EventHandler<AudioLevelEventArgs>? LevelUpdated;
    public event EventHandler<SpectrumEventArgs>? SpectrumUpdated;
    public event Action<char>? DtmfDigit;
    public event EventHandler<string>? Log;

    public bool IsRunning => _running;
    public string? LastError { get; private set; }
    public int DemodSampleRate => 22050;
    public int SourceSampleRate { get; private set; }
    public long FramesDecoded => _demod?.FrameCount ?? 0;
    public long BadFrames => _demod?.BadFrameCount ?? 0;

    public static string[] GetInputDevices()
    {
        try
        {
            using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            return enumerator.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture,
                NAudio.CoreAudioApi.DeviceState.Active)
                .Select(d => d.FriendlyName).ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    public static string[] GetOutputDevices()
    {
        try
        {
            var list = new List<string>();
            for (var i = 0; i < NAudio.Wave.WaveOut.DeviceCount; i++)
            {
                try { list.Add(NAudio.Wave.WaveOut.GetCapabilities(i).ProductName); }
                catch { }
            }
            return list.ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    public void Start(AppSettings settings)
    {
        Stop();
        _settings = settings;
        if (!settings.AudioEnabled) return;

        try
        {
            using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            NAudio.CoreAudioApi.MMDevice? device = null;
            var devices = enumerator.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture,
                NAudio.CoreAudioApi.DeviceState.Active);
            if (!string.IsNullOrWhiteSpace(settings.AudioInputDevice))
                device = devices.FirstOrDefault(d => d.FriendlyName == settings.AudioInputDevice);
            device ??= enumerator.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture,
                NAudio.CoreAudioApi.Role.Multimedia);

            _capture = new NAudio.CoreAudioApi.WasapiCapture(device);
            var wf = _capture.WaveFormat;
            SourceSampleRate = wf.SampleRate;
            _channels = wf.Channels;
            _isFloat = wf.Encoding == NAudio.Wave.WaveFormatEncoding.IeeeFloat && wf.BitsPerSample == 32;
            _bitsPerSample = wf.BitsPerSample;

            var parameters = (settings.AudioMode == "HF300"
                ? APRSlocus.Core.Modem.AfskParameters.Hf300
                : APRSlocus.Core.Modem.AfskParameters.Vhf1200) with
            {
                SampleRate = DemodSampleRate,
                TxDelayMs = settings.AudioTxDelayMs,
                Amplitude = settings.AudioAmplitude
            };
            _demod = new APRSlocus.Core.Modem.AfskDemodulator(parameters);
            _demod.OnFrame += frame =>
            {
                var tnc2 = APRSlocus.Core.Ax25.Ax25Codec.DecodeToTnc2(frame);
                if (tnc2 is not null) LineReceived?.Invoke(this, tnc2);
            };
            _resampler = new APRSlocus.Core.Modem.PcmResampler(wf.SampleRate, DemodSampleRate);
            _modulator = new APRSlocus.Core.Modem.AfskModulator(parameters);
            _dtmf = new APRSlocus.Core.Modem.DtmfDetector(DemodSampleRate);
            _dtmf.DigitDetected += d => DtmfDigit?.Invoke(d);

            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null)
                {
                    LastError = e.Exception.Message;
                    Log?.Invoke(this, "采集停止: " + e.Exception.Message);
                }
            };
            _capture.StartRecording();
            _running = true;
            Log?.Invoke(this, $"声卡已启动：{device.FriendlyName} · {wf.SampleRate}Hz/{wf.Channels}ch");
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log?.Invoke(this, "声卡启动失败: " + ex.Message);
            Stop();
        }
    }

    public void Stop()
    {
        _running = false;
        try { if (_capture is not null) { _capture.DataAvailable -= OnDataAvailable; _capture.StopRecording(); } } catch { }
        try { _capture?.Dispose(); } catch { }
        try { _player?.Stop(); _player?.Dispose(); } catch { }
        _capture = null;
        _player = null;
        _demod = null;
        _resampler = null;
        _dtmf = null;
        lock (_sync)
        {
            _lastSpectrum = DateTime.MinValue;
        }
    }

    private void OnDataAvailable(object? sender, NAudio.Wave.WaveInEventArgs e)
    {
        try
        {
            var count = 0;
            var need = e.BytesRecorded / Math.Max(1, (_bitsPerSample / 8) * _channels);
            if (_mono.Length < need) _mono = new float[need];

            if (_isFloat)
            {
                var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(
                    e.Buffer.AsSpan(0, e.BytesRecorded));
                for (var i = 0; i + _channels - 1 < span.Length; i += _channels)
                {
                    var sum = 0f;
                    for (var c = 0; c < _channels; c++) sum += span[i + c];
                    _mono[count++] = sum / _channels;
                }
            }
            else if (_bitsPerSample == 16)
            {
                var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(
                    e.Buffer.AsSpan(0, e.BytesRecorded));
                for (var i = 0; i + _channels - 1 < span.Length; i += _channels)
                {
                    var sum = 0f;
                    for (var c = 0; c < _channels; c++) sum += span[i + c] / 32768f;
                    _mono[count++] = sum / _channels;
                }
            }
            else if (_bitsPerSample == 32)
            {
                var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(
                    e.Buffer.AsSpan(0, e.BytesRecorded));
                for (var i = 0; i + _channels - 1 < span.Length; i += _channels)
                {
                    var sum = 0f;
                    for (var c = 0; c < _channels; c++) sum += span[i + c] / 2147483648f;
                    _mono[count++] = sum / _channels;
                }
            }
            else return;

            if (count == 0 || _resampler is null || _demod is null) return;
            var maxOut = (int)(count * (double)DemodSampleRate / SourceSampleRate) + 16;
            if (_resampled.Length < maxOut) _resampled = new float[maxOut];
            var produced = _resampler.Process(_mono.AsSpan(0, count), _resampled.AsSpan(0, maxOut));
            if (produced <= 0) return;

            _demod.Feed(_resampled.AsSpan(0, produced));
            _dtmf?.Feed(_resampled.AsSpan(0, produced));
            AppendSpectrum(_resampled.AsSpan(0, produced));

            LevelUpdated?.Invoke(this, new AudioLevelEventArgs
            {
                Level = _demod.Level,
                Peak = _demod.Peak,
                Synced = _demod.Synced,
                Frames = _demod.FrameCount,
                BadFrames = _demod.BadFrameCount
            });
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    private void AppendSpectrum(ReadOnlySpan<float> samples)
    {
        foreach (var s in samples)
        {
            _specRing[_specPos++] = s;
            if (_specPos >= _specRing.Length) _specPos = 0;
        }

        var now = DateTime.UtcNow;
        if (now - _lastSpectrum < TimeSpan.FromMilliseconds(100)) return;
        _lastSpectrum = now;

        var db = APRSlocus.Core.Modem.Spectrum.MagnitudeDb(_specRing);
        if (db.Length == 0) return;
        var bins = Math.Min(512, db.Length);
        var result = new float[bins];
        // 0..2205Hz 区间（AFSK 关注低频）
        var binHz = (double)DemodSampleRate / 2 / db.Length;
        for (var i = 0; i < bins; i++)
        {
            var hz = i * 2205.0 / bins;
            var idx = (int)(hz / binHz);
            result[i] = idx < db.Length ? (float)Math.Clamp((db[idx] + 90) / 90, 0, 1) : 0;
        }
        SpectrumUpdated?.Invoke(this, new SpectrumEventArgs
        {
            Db = result,
            SampleRate = DemodSampleRate,
            Level = _demod?.Level ?? 0
        });
    }

    public async Task<bool> SendTnc2Async(string tnc2, CancellationToken cancellationToken = default)
    {
        if (!_running || _modulator is null)
        {
            LastError = "声卡未启动";
            return false;
        }
        var ax25 = APRSlocus.Core.Ax25.Ax25Codec.EncodeTnc2(tnc2);
        if (ax25 is null) return false;
        var samples = _modulator.Modulate(ax25);

        return await Task.Run(() =>
        {
            var ptt = false;
            try
            {
                ptt = SetPtt(true);
                using var player = new NAudio.Wave.WaveOutEvent();
                var buffer = new NAudio.Wave.BufferedWaveProvider(
                    new NAudio.Wave.WaveFormat(DemodSampleRate, 16, 1))
                {
                    BufferDuration = TimeSpan.FromSeconds(10),
                    DiscardOnBufferOverflow = true
                };
                var bytes = new byte[samples.Length * 2];
                Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                buffer.AddSamples(bytes, 0, bytes.Length);
                player.Init(buffer);
                player.Play();
                var ms = (int)(samples.Length * 1000.0 / DemodSampleRate) + 350;
                Thread.Sleep(Math.Max(200, ms));
                player.Stop();
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Log?.Invoke(this, "声卡发送失败: " + ex.Message);
                return false;
            }
            finally
            {
                if (ptt) SetPtt(false);
            }
        }, cancellationToken);
    }

    private bool SetPtt(bool on)
    {
        if (_settings.PttMode == "Hamlib")
        {
            var rig = new APRSlocus.Core.Radios.RigctldClient(_settings.HamlibHost, _settings.HamlibPort);
            if (rig.SetPtt(on, out var error)) return true;
            LastError = "Hamlib PTT 失败: " + error;
            Log?.Invoke(this, LastError);
            return false;
        }

        if (_settings.PttMode is not ("SerialRts" or "SerialDtr")) return false;
        if (string.IsNullOrWhiteSpace(_settings.PttSerialPort)) return false;
        try
        {
            using var port = new System.IO.Ports.SerialPort(_settings.PttSerialPort, 9600);
            port.Open();
            if (_settings.PttMode == "SerialRts") port.RtsEnable = on;
            else port.DtrEnable = on;
            Thread.Sleep(30);
            return true;
        }
        catch (Exception ex)
        {
            LastError = "PTT 失败: " + ex.Message;
            return false;
        }
    }

    public void Dispose() => Stop();
}
