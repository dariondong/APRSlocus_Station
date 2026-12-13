namespace APRSlocus.Core.Aprs;

/// <summary>报文来源链路。</summary>
public enum AprsChannel
{
    AprsIs,
    KissTcp,
    KissSerial,
    Audio,
    Internal
}

public enum AprsPacketKind
{
    Unknown,
    Position,
    Weather,
    Message,
    Status,
    Telemetry,
    Object,
    Item,
    Query,
    UserDefined
}

public enum StationStatus
{
    Online,
    Moving,
    Stopped,
    Emergency,
    Offline
}

public enum StationTypeGroup
{
    Mobile,
    Fixed,
    Infra,
    Weather,
    Fmo,
    Other
}

public enum AprsMessageKind
{
    Normal,
    Ack,
    Reject,
    Bulletin,
    Announcement
}

/// <summary>解析后的位置信息。</summary>
public sealed record AprsPosition(
    double Latitude,
    double Longitude,
    string Symbol = ">",
    string SymbolTable = "/",
    string? Comment = null,
    double? SpeedKmh = null,
    double? CourseDegrees = null,
    double? AltitudeMeters = null,
    int Ambiguity = 0,
    string Format = "uncompressed",
    DateTime? FixTime = null);

/// <summary>APRS 气象数据（已统一为公制）。</summary>
public sealed record AprsWeather
{
    public double? WindDirection { get; init; }
    public double? WindSpeedKmh { get; init; }
    public double? WindGustKmh { get; init; }
    public double? TemperatureC { get; init; }
    public double? RainLastHourMm { get; init; }
    public double? RainLast24HoursMm { get; init; }
    public double? RainSinceMidnightMm { get; init; }
    public double? HumidityPercent { get; init; }
    public double? PressureHpa { get; init; }
    public double? SnowMm { get; init; }
    public double? Luminosity { get; init; }
    public DateTime? At { get; init; }
}

public sealed class TelemetryEquation
{
    public double A { get; set; }
    public double B { get; set; } = 1;
    public double C { get; set; }
    public double Apply(double raw) => A * raw * raw + B * raw + C;
}

public sealed class AprsTelemetry
{
    public string Sequence { get; set; } = "";
    public List<double> Analog { get; set; } = new();
    public bool[] Bits { get; set; } = Array.Empty<bool>();
    public List<string> Parameters { get; set; } = new();
    public List<string> Units { get; set; } = new();
    public List<TelemetryEquation> Equations { get; set; } = new();
    public string BitSense { get; set; } = "";
    public string Project { get; set; } = "";
    public DateTime? At { get; set; }

    public double AnalogValue(int i)
    {
        var raw = i < Analog.Count ? Analog[i] : 0;
        var eq = i < Equations.Count ? Equations[i] : new TelemetryEquation();
        return eq.Apply(raw);
    }
}

/// <summary>一条 APRS 消息（或 ack）。</summary>
public sealed record AprsMessageInfo(
    string Addressee,
    string Text,
    string? Id,
    bool RequiresAck,
    AprsMessageKind Kind,
    string? AckId)
{
    public static bool StartsWithAck(string text) =>
        text.StartsWith("ack", StringComparison.OrdinalIgnoreCase);
}

/// <summary>解析完成的 APRS 报文。</summary>
public sealed class AprsPacket
{
    public required string RawLine { get; init; }
    public string Source { get; init; } = "";
    public string Destination { get; init; } = "";
    public IReadOnlyList<string> Digipeaters { get; init; } = Array.Empty<string>();
    public string Path { get; init; } = "";
    public string Info { get; init; } = "";
    public DateTime ReceivedAt { get; init; } = DateTime.UtcNow;
    public AprsChannel Channel { get; init; }
    public string? Relay { get; init; }
    public AprsPacketKind Kind { get; init; }
    public AprsPosition? Position { get; init; }
    public AprsWeather? Weather { get; init; }
    public AprsMessageInfo? Message { get; init; }
    public AprsTelemetry? Telemetry { get; init; }
    public string? TelemetryDefinitionKey { get; init; }
    public string? TelemetryDefinitionPayload { get; init; }
    public string? StatusText { get; init; }
    public string? ObjectName { get; init; }
    public bool? ObjectAlive { get; init; }
    public string? ToCall { get; init; }

    public bool IsPosition => Position is not null;
    public bool IsWeather => Weather is not null;
    public bool IsMessage => Message is not null;
    public bool HasFix => Position is not null;

    public string DisplayType => Kind switch
    {
        AprsPacketKind.Position => "位置",
        AprsPacketKind.Weather => "气象",
        AprsPacketKind.Message => "消息",
        AprsPacketKind.Status => "状态",
        AprsPacketKind.Telemetry => "遥测",
        AprsPacketKind.Object => "对象",
        AprsPacketKind.Item => "条目",
        AprsPacketKind.Query => "查询",
        AprsPacketKind.UserDefined => "自定义",
        _ => "未知"
    };
}
