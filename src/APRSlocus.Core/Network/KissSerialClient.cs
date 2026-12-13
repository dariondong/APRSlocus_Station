using System.IO.Ports;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Ax25;

namespace APRSlocus.Core.Network;

/// <summary>KISS-over-Serial（蓝牙 SPP / USB 串口 TNC）。</summary>
public sealed class KissSerialClient : IAprsLink
{
    private readonly object _sync = new();
    private readonly KissDecoder _decoder = new();
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private SerialPort? _port;
    private volatile LinkState _state = LinkState.Disconnected;

    public KissSerialClient(string portName, int baudRate = 9600)
    {
        PortName = portName;
        BaudRate = baudRate;
        Name = $"KISS {portName} @ {baudRate}";
    }

    public string PortName { get; set; }
    public int BaudRate { get; set; }
    public string Name { get; }
    public AprsChannel Channel => AprsChannel.KissSerial;
    public LinkState State => _state;
    public string? LastError { get; private set; }
    public long FramesReceived { get; private set; }
    public long FramesSent { get; private set; }

    public event EventHandler<string>? LineReceived;
    public event EventHandler<LinkStatusEventArgs>? StatusChanged;
    public event EventHandler<string>? Log;

    public static string[] GetPorts() => SerialPort.GetPortNames().OrderBy(p => p).ToArray();

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_runTask is { IsCompleted: false }) return Task.CompletedTask;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _runTask = Task.Run(() => RunAsync(_cts.Token));
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        Task? t;
        lock (_sync)
        {
            _cts?.Cancel();
            t = _runTask;
        }
        try { if (t is not null) await t.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        finally
        {
            Close();
            SetState(LinkState.Disconnected, "已断开");
        }
    }

    public async Task<bool> SendTnc2Async(string tnc2, CancellationToken cancellationToken = default)
    {
        var ax25 = Ax25Codec.EncodeTnc2(tnc2);
        if (ax25 is null) return false;
        var port = _port;
        if (port is null || _state != LinkState.Connected) return false;
        try
        {
            var frame = Kiss.DataFrame(0, ax25);
            await port.BaseStream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await port.BaseStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            FramesSent++;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log?.Invoke(this, $"串口发送失败: {ex.Message}");
            return false;
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                SetState(LinkState.Connecting, $"正在打开串口 {PortName}…");
                var port = new SerialPort(PortName, BaudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 1000,
                    WriteTimeout = 2000,
                    DtrEnable = true,
                    RtsEnable = true
                };
                port.Open();
                _port = port;
                SetState(LinkState.Connected, "串口 KISS 已连接");
                attempt = 0;

                var buffer = new byte[4096];
                while (!ct.IsCancellationRequested)
                {
                    var n = await port.BaseStream.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (n <= 0) throw new IOException("串口连接已关闭");
                    foreach (var f in _decoder.Feed(buffer.AsSpan(0, n)))
                    {
                        if (!f.IsData) continue;
                        var ax = Ax25Codec.Decode(f.Payload);
                        if (ax is null) continue;
                        FramesReceived++;
                        LineReceived?.Invoke(this, ax.ToTnc2());
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) break;
                LastError = ex.Message;
                SetState(LinkState.Error, ex.Message, true);
                Log?.Invoke(this, $"串口异常: {ex.Message}");
            }
            finally
            {
                Close();
            }

            if (ct.IsCancellationRequested) break;
            var delay = Math.Min(60, 5 * (int)Math.Pow(2, Math.Min(attempt++, 3)));
            SetState(LinkState.Disconnected, $"{delay} 秒后重连…", true);
            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
        SetState(LinkState.Disconnected, "已断开");
    }

    private void Close()
    {
        try { _port?.Close(); } catch { }
        try { _port?.Dispose(); } catch { }
        _port = null;
    }

    private void SetState(LinkState state, string message, bool auto = false)
    {
        _state = state;
        StatusChanged?.Invoke(this, new LinkStatusEventArgs
        {
            State = state,
            Message = message,
            IsAutomaticReconnect = auto
        });
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _cts?.Dispose();
    }
}
