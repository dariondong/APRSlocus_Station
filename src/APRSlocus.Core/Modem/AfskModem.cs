using APRSlocus.Core.Ax25;

namespace APRSlocus.Core.Modem;

/// <summary>AFSK 调制器：AX.25 帧 → PCM16 单声道采样。</summary>
public sealed class AfskModulator
{
    public AfskModulator(AfskParameters? parameters = null)
    {
        Parameters = parameters ?? AfskParameters.Vhf1200;
        _maxSamples = (int)Math.Ceiling(Parameters.SamplesPerBit * 8 * 1200);
    }

    private readonly int _maxSamples;

    public AfskParameters Parameters { get; }

    public short[] Modulate(ReadOnlySpan<byte> ax25Frame)
    {
        var bits = Hdlc.FrameBits(ax25Frame.ToArray(), Parameters.PreambleFlags, Parameters.TailFlags);
        return ModulateBits(bits);
    }

    /// <summary>直接调制 HDLC 比特流（NRZI 编码在此完成）。</summary>
    public short[] ModulateBits(ReadOnlySpan<byte> hdlcBits)
    {
        var spb = Parameters.SamplesPerBit;
        var total = (int)Math.Round(hdlcBits.Length * spb);
        if (total <= 0) return Array.Empty<short>();

        var output = new short[total];
        var incMark = 2 * Math.PI * Parameters.MarkHz / Parameters.SampleRate;
        var incSpace = 2 * Math.PI * Parameters.SpaceHz / Parameters.SampleRate;
        var amp = Parameters.Amplitude * 32767.0;
        const double twoPi = 2 * Math.PI;

        var tone = 1;
        var toneBit = -1;
        var phase = 0.0;
        for (var n = 0; n < total; n++)
        {
            var bi = (int)(n / spb);
            var bit = bi < hdlcBits.Length ? hdlcBits[bi] : 1;
            if (bi != toneBit)
            {
                toneBit = bi;
                if (bit == 0) tone ^= 1;
            }
            phase += tone == 1 ? incMark : incSpace;
            if (phase >= twoPi) phase -= twoPi;
            var v = Math.Round(Math.Sin(phase) * amp);
            output[n] = (short)Math.Clamp(v, short.MinValue, short.MaxValue);
        }

        ApplyEdgeRamp(output);
        return output;
    }

    public byte[] ModulateToPcm16(ReadOnlySpan<byte> ax25Frame)
    {
        var samples = Modulate(ax25Frame);
        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private void ApplyEdgeRamp(short[] samples)
    {
        var ramp = (int)Math.Round(Parameters.SampleRate * 0.005);
        if (ramp * 2 >= samples.Length) return;
        for (var i = 0; i < ramp; i++)
        {
            var w = 0.5 - 0.5 * Math.Cos(Math.PI * i / ramp);
            samples[i] = (short)Math.Round(samples[i] * w);
            var j = samples.Length - 1 - i;
            samples[j] = (short)Math.Round(samples[j] * w);
        }
    }
}

/// <summary>
/// AFSK 1200 解调器（Bell 202）。
///
/// 信号链：
///   ① 去直流一阶高通；
///   ② 一比特长滑窗复数相关，比较 1200 Hz / 2200 Hz 能量；
///   ③ 数字锁相环（DPLL）在相关差过零点处牵引位时钟；
///   ④ 相位归零处取样 → NRZI 解码 → HDLC 去填充 / FCS 校验。
///
/// 与专业软 TNC 的差别：本实现内置单 slicer，全部算法为原生 C#；
/// 参数化采样率使其同样支持 HF 300 bd。
/// </summary>
public sealed class AfskDemodulator
{
    private readonly AfskParameters _params;
    private readonly int _n;
    private readonly double _spb;
    private readonly double[] _ring;
    private readonly double[] _cos1;
    private readonly double[] _sin1;
    private readonly double[] _cos2;
    private readonly double[] _sin2;
    private readonly HdlcDecoder _hdlc;

    private int _idx;
    private double _x1;
    private double _y1;
    private double _phase;
    private int _lastSign;
    private int _lastTone = -1;
    private double _level;
    private double _peak;
    private double _agcPeak = 0.1;
    private int _frames;
    private int _badFrames;
    private bool _synced;
    private int _goodRun;
    private int _badRun;

    public AfskDemodulator(AfskParameters? parameters = null)
    {
        _params = parameters ?? AfskParameters.Vhf1200;
        var n = (int)Math.Round(_params.SamplesPerBit);
        _n = Math.Max(4, n);
        _spb = _params.SamplesPerBit;
        _ring = new double[_n];
        _cos1 = new double[_n];
        _sin1 = new double[_n];
        _cos2 = new double[_n];
        _sin2 = new double[_n];

        var w1 = 2 * Math.PI * _params.MarkHz / _params.SampleRate;
        var w2 = 2 * Math.PI * _params.SpaceHz / _params.SampleRate;
        for (var k = 0; k < _n; k++)
        {
            _cos1[k] = Math.Cos(w1 * k);
            _sin1[k] = Math.Sin(w1 * k);
            _cos2[k] = Math.Cos(w2 * k);
            _sin2[k] = Math.Sin(w2 * k);
        }

        _hdlc = new HdlcDecoder
        {
            OnFrame = frame =>
            {
                _frames++;
                OnFrame?.Invoke(frame);
            },
            OnBadFrame = () => _badFrames++
        };
    }

    public AfskParameters Parameters => _params;
    public Action<byte[]>? OnFrame { get; set; }
    public double Level => _level;
    public double Peak => _peak;
    public int FrameCount => _frames;
    public int BadFrameCount => _badFrames;
    public bool Synced => _synced;
    public bool InFrame => _hdlc.InFrame;

    public void Reset()
    {
        _idx = 0;
        _x1 = 0;
        _y1 = 0;
        _phase = 0;
        _lastSign = 0;
        _lastTone = -1;
        _level = 0;
        _peak = 0;
        _agcPeak = 0.1;
        _frames = 0;
        _badFrames = 0;
        _synced = false;
        _goodRun = 0;
        _badRun = 0;
        _hdlc.Reset();
    }

    public List<byte[]> Feed(ReadOnlySpan<short> samples)
    {
        var outFrames = new List<byte[]>();
        var previous = OnFrame;
        OnFrame = f =>
        {
            outFrames.Add(f);
            previous?.Invoke(f);
        };
        try
        {
            foreach (var s in samples) ProcessSample(s / 32768.0);
        }
        finally
        {
            OnFrame = previous;
        }
        return outFrames;
    }

    public List<byte[]> Feed(ReadOnlySpan<float> samples)
    {
        var outFrames = new List<byte[]>();
        var previous = OnFrame;
        OnFrame = f =>
        {
            outFrames.Add(f);
            previous?.Invoke(f);
        };
        try
        {
            foreach (var s in samples) ProcessSample(s);
        }
        finally
        {
            OnFrame = previous;
        }
        return outFrames;
    }

    public List<byte[]> FeedPcm16(ReadOnlySpan<byte> bytes)
    {
        var count = bytes.Length / 2;
        var samples = new short[count];
        for (var i = 0; i < count; i++)
            samples[i] = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
        return Feed(samples);
    }

    private void ProcessSample(double x)
    {
        // 慢速 AGC：把输入拉到接近满幅，避免声卡音量过小导致相关器动态范围不足
        var abs = Math.Abs(x);
        if (abs > _agcPeak) _agcPeak = abs;
        else _agcPeak *= 0.99995;
        if (_agcPeak < 0.02) _agcPeak = 0.02;
        var gain = Math.Min(12.0, 0.9 / _agcPeak);
        var xn = Math.Clamp(x * gain, -1.0, 1.0);

        // ① 一阶高通去直流
        var y = xn - _x1 + 0.995 * _y1;
        _x1 = xn;
        _y1 = y;

        _ring[_idx] = y;
        double c1 = 0, s1 = 0, c2 = 0, s2 = 0;
        var j = _idx;
        for (var k = 0; k < _n; k++)
        {
            var v = _ring[j];
            c1 += v * _cos1[k];
            s1 += v * _sin1[k];
            c2 += v * _cos2[k];
            s2 += v * _sin2[k];
            if (--j < 0) j = _n - 1;
        }
        _idx++;
        if (_idx >= _n) _idx = 0;

        var m1 = c1 * c1 + s1 * s1;
        var m2 = c2 * c2 + s2 * s2;
        var d = m1 - m2;

        var lv = Math.Sqrt(m1 + m2) / (_n / 2.0);
        _level = lv > 1.0 ? 1.0 : lv;
        if (_level > _peak) _peak = _level;
        else _peak *= 0.9995;

        // ② DPLL：相关差过零点 = 比特中心（因果窗半比特群时延）
        var sign = d > 0 ? 1 : (d < 0 ? -1 : _lastSign);
        if (sign != 0 && _lastSign != 0 && sign != _lastSign)
        {
            var err = _spb / 2 - _phase;
            if (err > _spb / 2) err -= _spb;
            else if (err < -_spb / 2) err += _spb;
            if (Math.Abs(err) < _spb * 0.35)
            {
                _phase += err * 0.22;
                _goodRun++;
                _badRun = 0;
                if (_goodRun > 24) _synced = true;
            }
        }
        else
        {
            _badRun++;
            if (_badRun > 200)
            {
                _synced = false;
                _goodRun = 0;
            }
        }
        _lastSign = sign;

        _phase += 1.0;
        if (_phase >= _spb)
        {
            _phase -= _spb;
            var tone = d > 0 ? 1 : 0;
            if (_lastTone < 0)
            {
                _lastTone = tone;
            }
            else
            {
                var bit = tone == _lastTone ? 1 : 0;
                _lastTone = tone;
                _hdlc.FeedBit(bit);
            }
        }
    }
}
