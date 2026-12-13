using APRSlocus.Core.Aprs;
using APRSlocus.Core.Beacon;
using APRSlocus.Core.Messaging;
using APRSlocus.Core.Network;
using APRSlocus.Core.Settings;
using APRSlocus.Core.Stations;

namespace APRSlocus.Core.Services;

public sealed class ChannelStatusEventArgs : EventArgs
{
    public required AprsChannel Channel { get; init; }
    public required LinkState State { get; init; }
    public string Message { get; init; } = "";
}

/// <summary>
/// 链路聚合与统一解析管线。所有来源（APRS-IS / KISS TCP / 串口 / 声卡）
/// 的 TNC2 文本都从这里进入：解析 → 台站库 → 报文日志 → 消息服务。
/// </summary>
public sealed class AprsChannelManager : IAsyncDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<string, DateTime> _gateSeen = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _gateWindow = DateTime.UtcNow;
    private int _gateCount;

    public AprsChannelManager(
        StationStore stations,
        PacketLog packets,
        MessageService messages)
    {
        Stations = stations;
        Packets = packets;
        Messages = messages;
        Messages.SendRawAsync = SendTnc2Async;
    }

    public StationStore Stations { get; }
    public PacketLog Packets { get; }
    public MessageService Messages { get; }
    public DigipeaterService? Digipeater { get; set; }

    public AprsIsClient? AprsIs { get; private set; }
    public KissTcpClient? KissTcp { get; private set; }
    public KissSerialClient? KissSerial { get; private set; }

    /// <summary>声卡 AFSK 发送委托（由 App 注入）。</summary>
    public Func<string, CancellationToken, Task<bool>>? AudioTx { get; set; }
    public bool AudioConnected { get; set; }

    public string MyCall { get; set; } = "";
    public string DefaultTxChannel { get; set; } = "Auto";
    public bool RfToIsGate { get; set; }
    public string GateCallsign { get; set; } = "";

    public event EventHandler<AprsPacket>? PacketParsed;
    public event EventHandler<string>? Log;
    public event EventHandler<ChannelStatusEventArgs>? ChannelStatusChanged;

    public LinkState GetState(AprsChannel channel) => channel switch
    {
        AprsChannel.AprsIs => AprsIs?.State ?? LinkState.Disconnected,
        AprsChannel.KissTcp => KissTcp?.State ?? LinkState.Disconnected,
        AprsChannel.KissSerial => KissSerial?.State ?? LinkState.Disconnected,
        AprsChannel.Audio => AudioConnected ? LinkState.Connected : LinkState.Disconnected,
        _ => LinkState.Disconnected
    };

    public bool AnyConnected =>
        GetState(AprsChannel.AprsIs) is LinkState.Connected or LinkState.Unverified ||
        GetState(AprsChannel.KissTcp) == LinkState.Connected ||
        GetState(AprsChannel.KissSerial) == LinkState.Connected ||
        AudioConnected;

    public async Task ApplySettingsAsync(AppSettings settings, bool startLinks)
    {
        await StopLinksAsync().ConfigureAwait(false);

        MyCall = settings.FullCallsign;
        Messages.MyCall = settings.FullCallsign;
        Messages.DestinationHeader = settings.Destination;
        Messages.AutoAck = settings.AutoAck;
        Messages.AcceptOtherSsid = settings.AcceptOtherSsidMessages;
        RfToIsGate = settings.RfToIsGate;
        GateCallsign = string.IsNullOrWhiteSpace(settings.GateCallsign)
            ? settings.FullCallsign : settings.GateCallsign;
        DefaultTxChannel = settings.DefaultTxChannel;

        if (!string.IsNullOrWhiteSpace(settings.AprsIsHost) && !string.IsNullOrWhiteSpace(settings.FullCallsign))
        {
            AprsIs = new AprsIsClient(new AprsIsOptions
            {
                Host = settings.AprsIsHost.Trim(),
                Port = settings.AprsIsPort,
                Callsign = settings.FullCallsign,
                Passcode = settings.AprsIsPasscode,
                Filter = settings.AprsIsFilter,
                UseTls = settings.AprsIsTls
            });
            WireAprsIs(AprsIs);
        }

        if (settings.KissTcpEnabled)
        {
            KissTcp = new KissTcpClient(settings.KissTcpHost, settings.KissTcpPort);
            WireKiss(KissTcp);
        }

        if (settings.KissSerialEnabled && !string.IsNullOrWhiteSpace(settings.KissSerialPort))
        {
            KissSerial = new KissSerialClient(settings.KissSerialPort, settings.KissSerialBaud);
            WireKissSerial(KissSerial);
        }

        if (startLinks)
        {
            await StartLinksAsync().ConfigureAwait(false);
        }
    }

    public async Task StartLinksAsync()
    {
        if (AprsIs is not null) await AprsIs.StartAsync().ConfigureAwait(false);
        if (KissTcp is not null) await KissTcp.StartAsync().ConfigureAwait(false);
        if (KissSerial is not null) await KissSerial.StartAsync().ConfigureAwait(false);
    }

    public async Task StopLinksAsync()
    {
        if (AprsIs is not null)
        {
            await AprsIs.StopAsync().ConfigureAwait(false);
            await AprsIs.DisposeAsync().ConfigureAwait(false);
            AprsIs = null;
        }
        if (KissTcp is not null)
        {
            await KissTcp.StopAsync().ConfigureAwait(false);
            await KissTcp.DisposeAsync().ConfigureAwait(false);
            KissTcp = null;
        }
        if (KissSerial is not null)
        {
            await KissSerial.StopAsync().ConfigureAwait(false);
            await KissSerial.DisposeAsync().ConfigureAwait(false);
            KissSerial = null;
        }
    }

    private void WireAprsIs(AprsIsClient client)
    {
        client.LineReceived += (_, line) => IngestLine(line, AprsChannel.AprsIs);
        client.StatusChanged += (_, e) => ChannelStatusChanged?.Invoke(this, new ChannelStatusEventArgs
        {
            Channel = AprsChannel.AprsIs, State = e.State, Message = e.Message
        });
        client.Log += (_, msg) => Log?.Invoke(this, "[APRS-IS] " + msg);
    }

    private void WireKiss(KissTcpClient client)
    {
        client.LineReceived += (_, line) => IngestLine(line, AprsChannel.KissTcp);
        client.StatusChanged += (_, e) => ChannelStatusChanged?.Invoke(this, new ChannelStatusEventArgs
        {
            Channel = AprsChannel.KissTcp, State = e.State, Message = e.Message
        });
        client.Log += (_, msg) => Log?.Invoke(this, "[KISS] " + msg);
    }

    private void WireKissSerial(KissSerialClient client)
    {
        client.LineReceived += (_, line) => IngestLine(line, AprsChannel.KissSerial);
        client.StatusChanged += (_, e) => ChannelStatusChanged?.Invoke(this, new ChannelStatusEventArgs
        {
            Channel = AprsChannel.KissSerial, State = e.State, Message = e.Message
        });
        client.Log += (_, msg) => Log?.Invoke(this, "[KISS] " + msg);
    }

    /// <summary>统一入口：一行 TNC2 文本。</summary>
    public AprsPacket? IngestLine(string line, AprsChannel channel, bool allowGate = true)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        if (line[0] == '#')
        {
            if (channel == AprsChannel.AprsIs && line.Contains("logresp", StringComparison.OrdinalIgnoreCase))
                Log?.Invoke(this, line);
            return null;
        }

        var packet = AprsParser.ParseTnc2(line, channel);
        if (packet is null) return null;

        Packets.Add(packet);
        Stations.Apply(packet);
        Messages.ProcessPacket(packet);
        PacketParsed?.Invoke(this, packet);

        if (channel is AprsChannel.KissTcp or AprsChannel.KissSerial or AprsChannel.Audio)
            Digipeater?.Consider(line, channel);

        if (allowGate && channel is AprsChannel.KissTcp or AprsChannel.KissSerial or AprsChannel.Audio)
            ConsiderGateToInternet(packet);

        return packet;
    }

    /// <summary>发送一行 TNC2；若指定链路不可用则自动回退到可用链路。</summary>
    public async Task<bool> SendTnc2Async(string line, AprsChannel requested, CancellationToken ct = default)
    {
        var channel = ResolveTxChannel(requested);
        var ok = channel switch
        {
            AprsChannel.AprsIs => AprsIs is not null && await AprsIs.SendTnc2Async(line, ct).ConfigureAwait(false),
            AprsChannel.KissTcp => KissTcp is not null && await KissTcp.SendTnc2Async(line, ct).ConfigureAwait(false),
            AprsChannel.KissSerial => KissSerial is not null && await KissSerial.SendTnc2Async(line, ct).ConfigureAwait(false),
            AprsChannel.Audio => AudioTx is not null && await AudioTx(line, ct).ConfigureAwait(false),
            _ => false
        };
        Log?.Invoke(this, ok
            ? $"[TX/{channel}] {line}"
            : $"[TX失败/{channel}] {line}");
        return ok;
    }

    public AprsChannel ResolveTxChannel(AprsChannel requested)
    {
        if (requested != AprsChannel.Internal && GetState(requested) is LinkState.Connected or LinkState.Unverified)
            return requested;

        if (!string.Equals(DefaultTxChannel, "Auto", StringComparison.OrdinalIgnoreCase) &&
            Enum.TryParse<AprsChannel>(DefaultTxChannel, true, out var forced) &&
            GetState(forced) is LinkState.Connected or LinkState.Unverified)
            return forced;

        if (GetState(AprsChannel.AprsIs) is LinkState.Connected or LinkState.Unverified) return AprsChannel.AprsIs;
        if (GetState(AprsChannel.KissTcp) == LinkState.Connected) return AprsChannel.KissTcp;
        if (GetState(AprsChannel.KissSerial) == LinkState.Connected) return AprsChannel.KissSerial;
        if (AudioConnected) return AprsChannel.Audio;
        return requested;
    }

    private void ConsiderGateToInternet(AprsPacket packet)
    {
        if (!RfToIsGate || AprsIs is null || AprsIs.State is not (LinkState.Connected or LinkState.Unverified))
            return;
        if (packet.Path.Contains("TCPIP", StringComparison.OrdinalIgnoreCase) ||
            packet.Path.Contains("TCPXX", StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(packet.Source, MyCall, StringComparison.OrdinalIgnoreCase)) return;

        var now = DateTime.UtcNow;
        lock (_sync)
        {
            if ((now - _gateWindow).TotalMinutes >= 1)
            {
                _gateWindow = now;
                _gateCount = 0;
            }
            if (_gateCount >= 60) return; // 每分钟最多 60 条，保护 APRS-IS
            if (_gateSeen.TryGetValue(packet.RawLine, out var t) && (now - t).TotalSeconds < 30) return;
            _gateSeen[packet.RawLine] = now;
            if (_gateSeen.Count > 2000)
            {
                foreach (var k in _gateSeen.Where(kv => (now - kv.Value).TotalSeconds > 60).Select(kv => kv.Key).Take(1000).ToArray())
                    _gateSeen.Remove(k);
            }
            _gateCount++;
        }

        _ = AprsIs.SendLineAsync(packet.RawLine).ContinueWith(t =>
        {
            if (t.IsFaulted) Log?.Invoke(this, "[iGate] 转递失败: " + t.Exception?.GetBaseException().Message);
        }, TaskScheduler.Default);
    }

    public async ValueTask DisposeAsync()
    {
        await StopLinksAsync().ConfigureAwait(false);
        Messages.Dispose();
    }
}
