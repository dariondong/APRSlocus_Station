using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Network;

public enum LinkState
{
    Disconnected,
    Connecting,
    Connected,
    Unverified,
    Error
}

public sealed class LinkStatusEventArgs : EventArgs
{
    public required LinkState State { get; init; }
    public string Message { get; init; } = "";
    public bool IsAutomaticReconnect { get; init; }
}

/// <summary>统一的 APRS 链路接口（APRS-IS / KISS TCP / KISS 串口）。</summary>
public interface IAprsLink : IAsyncDisposable
{
    string Name { get; }
    AprsChannel Channel { get; }
    LinkState State { get; }
    string? LastError { get; }
    event EventHandler<string>? LineReceived;      // TNC2 文本
    event EventHandler<LinkStatusEventArgs>? StatusChanged;
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
    Task<bool> SendTnc2Async(string tnc2, CancellationToken cancellationToken = default);
}

public sealed record AprsIsOptions
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 14580;
    public string Callsign { get; init; } = "";
    public int Passcode { get; init; } = -1;
    public string Filter { get; init; } = "";
    public bool UseTls { get; init; }
    public string Software { get; init; } = "APRSlocusStation";
    public string Version { get; init; } = "1.0.0";
    public bool AutoReconnect { get; init; } = true;
}
