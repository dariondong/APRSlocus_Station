using APRSlocus.Core.Aprs;
using APRSlocus.Core.Services;
using APRSlocus.Core.Stations;
using APRSlocusStation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace APRSlocusStation.ViewModels;

public sealed class PacketRow
{
    public PacketRow(PacketRecord record)
    {
        Record = record;
        var p = record.Packet;
        TimeText = p.ReceivedAt.ToLocalTime().ToString("HH:mm:ss");
        Source = p.Source;
        Destination = p.Destination;
        Kind = p.Kind;
        Raw = p.RawLine;
        Info = p.Info;
        Path = string.IsNullOrEmpty(p.Path) ? "--" : p.Path;
        Position = p.Position is null ? "" : $"{p.Position.Latitude:F5}, {p.Position.Longitude:F5}";
        Latitude = p.Position?.Latitude;
        Longitude = p.Position?.Longitude;
    }

    public PacketRecord Record { get; }
    public string TimeText { get; }
    public string Source { get; }
    public string Destination { get; }
    public string Type => Loc.T(Record.Packet.DisplayType);
    public AprsPacketKind Kind { get; }
    public string Summary => Loc.TranslateDynamic(Record.Summary);
    public string Raw { get; }
    public string Info { get; }
    public string Path { get; }
    public string Channel => Record.Packet.Channel switch
    {
        AprsChannel.AprsIs => "APRS-IS",
        AprsChannel.KissTcp => "KISS TCP",
        AprsChannel.KissSerial => Loc.T("串口"),
        AprsChannel.Audio => Loc.T("声卡"),
        _ => Loc.T("内置")
    };
    public string Position { get; }
    public double? Latitude { get; }
    public double? Longitude { get; }
}

public sealed class LogRow
{
    public LogRow(LogEntry entry)
    {
        Entry = entry;
        TimeText = entry.Time.ToString("HH:mm:ss.fff");
        Level = entry.Level;
        LevelText = entry.Level switch
        {
            LogLevel.Debug => "DBG",
            LogLevel.Info => "INF",
            LogLevel.Warn => "WRN",
            LogLevel.Error => "ERR",
            _ => "?"
        };
        Source = entry.Source;
        Message = entry.Message;
    }

    public LogEntry Entry { get; }
    public string TimeText { get; }
    public LogLevel Level { get; }
    public string LevelText { get; }
    public string Source { get; }
    public string Message { get; }
}
