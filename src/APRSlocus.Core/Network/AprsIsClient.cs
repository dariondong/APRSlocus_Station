using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Network;

/// <summary>
/// APRS-IS 客户端。
///
/// 特性：TCP/TLS、登录验证（# logresp）、服务端过滤器、25 秒心跳、
/// 断线渐进重连（8 → 16 → 32 → 60 秒）。所有 IO 在后台任务中完成。
/// </summary>
public sealed class AprsIsClient : IAprsLink
{
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private TcpClient? _client;
    private Stream? _stream;
    private StreamWriter? _writer;
    private volatile LinkState _state = LinkState.Disconnected;

    public AprsIsClient(AprsIsOptions options)
    {
        Options = options;
        Name = $"APRS-IS {options.Host}:{options.Port}";
    }

    public AprsIsOptions Options { get; private set; }
    public string Name { get; }
    public AprsChannel Channel => AprsChannel.AprsIs;
    public LinkState State => _state;
    public string? LastError { get; private set; }
    public bool Verified { get; private set; }
    public DateTime? ConnectedAt { get; private set; }
    public long BytesReceived { get; private set; }
    public long LinesReceived { get; private set; }

    public event EventHandler<string>? LineReceived;
    public event EventHandler<LinkStatusEventArgs>? StatusChanged;
    public event EventHandler<string>? Log;

    public void UpdateOptions(AprsIsOptions options)
    {
        Options = options;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_runTask is { IsCompleted: false }) return Task.CompletedTask;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _runTask = Task.Run(() => RunAsync(_cts.Token), CancellationToken.None);
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        Task? task;
        lock (_sync)
        {
            _cts?.Cancel();
            task = _runTask;
        }
        try { if (task is not null) await task.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        finally
        {
            CloseSocket();
            SetState(LinkState.Disconnected, "已断开");
        }
    }

    public async Task<bool> SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        var writer = _writer;
        if (writer is null || _state is not (LinkState.Connected or LinkState.Unverified))
        {
            LastError = "APRS-IS 未连接";
            return false;
        }
        try
        {
            await writer.WriteAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.WriteAsync("\r\n".AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log?.Invoke(this, $"发送失败: {ex.Message}");
            return false;
        }
    }

    public Task<bool> SendTnc2Async(string tnc2, CancellationToken cancellationToken = default) =>
        SendLineAsync(tnc2, cancellationToken);

    public Task<bool> SendFilterAsync(string filter) =>
        SendLineAsync("#filter " + filter);

    private async Task RunAsync(CancellationToken ct)
    {
        var delays = new[] { 8, 16, 32, 60 };
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                SetState(LinkState.Connecting, $"正在连接 {Options.Host}:{Options.Port}…");
                await ConnectAndReadAsync(ct).ConfigureAwait(false);
                attempt = 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                SetState(LinkState.Error, ex.Message, true);
                Log?.Invoke(this, $"连接异常: {ex.Message}");
            }
            finally
            {
                CloseSocket();
                ConnectedAt = null;
            }

            if (ct.IsCancellationRequested || !Options.AutoReconnect) break;
            var delay = delays[Math.Min(attempt, delays.Length - 1)];
            attempt++;
            SetState(LinkState.Disconnected, $"{delay} 秒后重连…", true);
            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
        SetState(LinkState.Disconnected, "已断开");
    }

    private async Task ConnectAndReadAsync(CancellationToken ct)
    {
        var client = new TcpClient { NoDelay = true };
        _client = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await client.ConnectAsync(Options.Host, Options.Port, timeout.Token).ConfigureAwait(false);

        Stream stream = client.GetStream();
        if (Options.UseTls)
        {
            var ssl = new SslStream(stream, false);
            await ssl.AuthenticateAsClientAsync(Options.Host).ConfigureAwait(false);
            stream = ssl;
        }
        _stream = stream;

        var writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };
        _writer = writer;

        var baseCall = Options.Callsign.Split('-')[0];
        var pass = Options.Passcode >= 0 ? Options.Passcode : AprsPasscode.Compute(baseCall);
        var login = $"user {Options.Callsign} pass {pass} vers {Options.Software} {Options.Version}";
        if (!string.IsNullOrWhiteSpace(Options.Filter)) login += " filter " + Options.Filter;
        await writer.WriteLineAsync(login.AsMemory(), ct).ConfigureAwait(false);
        Log?.Invoke(this, $"登录: user {Options.Callsign} pass {pass}{(Options.Filter.Length > 0 ? " filter " + Options.Filter : "")}");

        SetState(LinkState.Connected, "已连接，等待服务器验证…");
        ConnectedAt = DateTime.UtcNow;

        using var reader = new StreamReader(stream, new UTF8Encoding(false), false, 16384, leaveOpen: true);
        var lastTx = DateTime.UtcNow;

        while (!ct.IsCancellationRequested)
        {
            // 25 秒心跳，防止空闲被服务器断开
            if (DateTime.UtcNow - lastTx > TimeSpan.FromSeconds(25))
            {
                try
                {
                    await writer.WriteLineAsync("# APRSlocusStation keepalive".AsMemory(), ct).ConfigureAwait(false);
                    lastTx = DateTime.UtcNow;
                }
                catch { /* 读循环会捕获断开 */ }
            }

            string? line;
            using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                readCts.CancelAfter(TimeSpan.FromSeconds(30));
                try
                {
                    line = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    continue; // 空闲超时：继续心跳
                }
            }

            if (line is null) throw new IOException("服务器关闭了连接");
            BytesReceived += line.Length + 2;
            LinesReceived++;

            if (line.StartsWith("#", StringComparison.Ordinal))
            {
                if (AprsPasscode.TryParseLogResp(line, out _, out var verified))
                {
                    Verified = verified;
                    if (verified)
                    {
                        SetState(LinkState.Connected, "登录已验证");
                        Log?.Invoke(this, "登录通过服务器验证");
                    }
                    else
                    {
                        SetState(LinkState.Unverified, "登录未验证：呼号或 passcode 不正确");
                        Log?.Invoke(this, "警告：登录未验证（unverified）");
                    }
                }
                else if (line.Contains("filter", StringComparison.OrdinalIgnoreCase))
                {
                    Log?.Invoke(this, line);
                }
            }

            LineReceived?.Invoke(this, line);
        }
    }

    private void CloseSocket()
    {
        try { _writer?.Dispose(); } catch { }
        try { _stream?.Dispose(); } catch { }
        try { _client?.Close(); } catch { }
        _writer = null;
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
