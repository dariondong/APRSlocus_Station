using System.IO.Ports;
using APRSlocus.Core.Nmea;

namespace APRSlocus.Core.Services;

/// <summary>NMEA GPS 串口输入（GGA/RMC/GLL）。</summary>
public sealed class GpsService : IDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _task;
    private volatile bool _running;

    public bool IsRunning => _running;
    public string? LastError { get; private set; }
    public NmeaFix? LastFix { get; private set; }
    public event EventHandler<NmeaFix>? FixReceived;
    public event EventHandler<string>? Log;

    public void Start(string portName, int baudRate)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(portName)) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _task = Task.Run(() => RunAsync(portName, baudRate, ct), ct);
    }

    private async Task RunAsync(string portName, int baudRate, CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 1000,
                    DtrEnable = true,
                    RtsEnable = true
                };
                port.Open();
                _running = true;
                Log?.Invoke(this, $"GPS 已打开 {portName} @ {baudRate}");
                attempt = 0;
                using var reader = new StreamReader(port.BaseStream);
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null) break;
                    if (NmeaParser.TryParse(line, out var fix))
                    {
                        LastFix = fix;
                        FixReceived?.Invoke(this, fix);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) break;
                LastError = ex.Message;
                _running = false;
                Log?.Invoke(this, "GPS 异常: " + ex.Message);
                var delay = Math.Min(60, 5 * (int)Math.Pow(2, Math.Min(attempt++, 3)));
                try { await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
        _running = false;
    }

    public void Stop()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _task?.Wait(500); } catch { }
        _cts?.Dispose();
        _cts = null;
        _task = null;
    }

    public void Dispose() => Stop();
}
