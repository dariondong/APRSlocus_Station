using System.Net.Sockets;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Ax25;

namespace APRSlocus.Core.Network;

/// <summary>
/// KISS-over-TCP 客户端（通用 TNC 接口）。用于连接支持 KISS TCP 的
/// 外部 TNC 或网络调制解调器；内置 AFSK 调制解调器不依赖此链路。
/// </summary>
public sealed class KissTcpClient : IAprsLink
{
    private readonly object _sync = new();
    private readonly KissDecoder _decoder = new();
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private volatile LinkState _state = LinkState.Disconnected;

    public KissTcpClient(string host, int port, string name = "KISS TCP")
    {
        Host = host;
        Port = port;
        Name = $"{name} {host}:{port}";
    }

    public string Host { get; set; }
    public int Port { get; set; }
    public string Name { get; }
    public AprsChannel Channel => AprsChannel.KissTcp;
    public LinkState State => _state;
    public string? LastError { get; private set; }
    public long FramesReceived { get; private set; }
    public long FramesSent { get; private set; }
    public long BadFrames { get; private set; }

    public event EventHandler<string>? LineReceived;
    public event EventHandler<LinkStatusEventArgs>? StatusChanged;
    public event EventHandler<string>? Log;
    public event EventHandler<byte[]>? Ax25Received;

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
        if (ax25 is null)
        {
            LastError = "TNC2 格式不合法";
            return false;
        }
        return await SendAx25Async(ax25, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SendAx25Async(byte[] ax25, CancellationToken cancellationToken = default)
    {
        var stream = _stream;
        if (stream is null || _state != LinkState.Connected) return false;
        try
        {
            var frame = Kiss.DataFrame(0, ax25);
            await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            FramesSent++;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log?.Invoke(this, $"KISS 发送失败: {ex.Message}");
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
                SetState(LinkState.Connecting, $"正在连接 KISS {Host}:{Port}…");
                var client = new TcpClient { NoDelay = true };
                _client = client;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await client.ConnectAsync(Host, Port, timeout.Token).ConfigureAwait(false);
                _stream = client.GetStream();
                SetState(LinkState.Connected, "KISS 已连接");
                attempt = 0;

                var buffer = new byte[4096];
                while (!ct.IsCancellationRequested)
                {
                    var n = await _stream.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (n <= 0) throw new IOException("KISS 连接已关闭");
                    var frames = _decoder.Feed(buffer.AsSpan(0, n));
                    foreach (var f in frames)
                    {
                        if (!f.IsData) continue;
                        var ax = Ax25Codec.Decode(f.Payload);
                        if (ax is null)
                        {
                            BadFrames++;
                            continue;
                        }
                        FramesReceived++;
                        Ax25Received?.Invoke(this, f.Payload);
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
                Log?.Invoke(this, $"KISS 连接异常: {ex.Message}");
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
        try { _stream?.Dispose(); } catch { }
        try { _client?.Close(); } catch { }
        _stream = null;
        _client = null;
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
