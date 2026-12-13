using APRSlocus.Core.Aprs;
using APRSlocus.Core.Geo;

namespace APRSlocus.Core.Stations;

public sealed record TrackPoint(double Latitude, double Longitude, DateTime Time, double? SpeedKmh = null, double? AltitudeMeters = null);

/// <summary>
/// 台站状态（线程安全的可变对象）。所有写入由 <see cref="StationStore"/> 在
/// 单台站锁内完成；UI 读取的是快照字段，允许极小概率读到旧值。
/// </summary>
public sealed class Station
{
    public Station(string call, double latitude, double longitude)
    {
        Call = call.ToUpperInvariant();
        Latitude = latitude;
        Longitude = longitude;
        FirstHeard = DateTime.UtcNow;
        LastHeard = DateTime.UtcNow;
    }

    internal readonly object Sync = new();

    public string Call { get; }
    public string Alias { get; set; } = "";
    public double Latitude { get; internal set; }
    public double Longitude { get; internal set; }
    public double? AltitudeMeters { get; internal set; }
    public double? SpeedKmh { get; internal set; }
    public double? CourseDegrees { get; internal set; }
    public string Symbol { get; internal set; } = ">";
    public string SymbolTable { get; internal set; } = "/";
    public string? Comment { get; internal set; }
    public string? StatusText { get; internal set; }
    public string? Path { get; internal set; }
    public string? ToCall { get; internal set; }
    public DateTime FirstHeard { get; internal set; }
    public DateTime LastHeard { get; internal set; }
    public DateTime? PositionTime { get; internal set; }
    public AprsWeather? Weather { get; internal set; }
    public AprsTelemetry? Telemetry { get; internal set; }
    public string? LastRaw { get; internal set; }
    public AprsChannel HeardVia { get; internal set; }
    public bool Favorite { get; set; }
    public bool Manual { get; set; }
    public bool Remote { get; set; }
    public bool IsObject { get; internal set; }
    public string? ObjectOwner { get; internal set; }
    public long PacketCount { get; internal set; }
    public List<TrackPoint> Track { get; } = new();
    public int MaxTrackPoints { get; set; } = 1000;

    public string BaseCall
    {
        get
        {
            var i = Call.IndexOf('-');
            return i > 0 ? Call[..i] : Call;
        }
    }

    public int Ssid
    {
        get
        {
            var i = Call.IndexOf('-');
            return i > 0 && int.TryParse(Call[(i + 1)..], out var s) ? s : 0;
        }
    }

    public static int OnlineWindowSeconds { get; set; } = 300;

    public StationStatus EffectiveStatus
    {
        get
        {
            if (Symbol == "!" && SymbolTable is "/" or "\\") return StationStatus.Emergency;
            var age = DateTime.UtcNow - LastHeard;
            if (age.TotalSeconds >= OnlineWindowSeconds) return StationStatus.Offline;
            if (SpeedKmh is > 1.5) return StationStatus.Moving;
            return StationStatus.Stopped;
        }
    }

    public bool IsOnline => EffectiveStatus != StationStatus.Offline;

    public StationTypeGroup TypeGroup
    {
        get
        {
            if (IsObject && Comment?.Contains("FMO", StringComparison.OrdinalIgnoreCase) == true)
                return StationTypeGroup.Fmo;
            if (Comment?.Contains("FMO", StringComparison.OrdinalIgnoreCase) == true)
                return StationTypeGroup.Fmo;
            switch (Symbol)
            {
                case ">":
                case "<":
                case "c":
                case "k":
                case "x":
                case "j":
                    return StationTypeGroup.Mobile;
                case "!":
                case "/":
                case "_":
                    return StationTypeGroup.Fixed;
                case "R":
                case "#":
                case "&":
                    return StationTypeGroup.Infra;
                case "W":
                case "w":
                    return StationTypeGroup.Weather;
                default:
                    return StationTypeGroup.Other;
            }
        }
    }

    public string TypeGroupLabel => TypeGroup switch
    {
        StationTypeGroup.Mobile => "移动",
        StationTypeGroup.Fixed => "固定",
        StationTypeGroup.Infra => "中继",
        StationTypeGroup.Weather => "气象",
        StationTypeGroup.Fmo => "FMO",
        _ => "其他"
    };

    public string Grid => GeoMath.Maidenhead(Latitude, Longitude);

    public double DistanceKmTo(double lat, double lon) =>
        GeoMath.DistanceKm(Latitude, Longitude, lat, lon);

    public double BearingFrom(double lat, double lon) =>
        GeoMath.Bearing(lat, lon, Latitude, Longitude);

    public string LastSeenText
    {
        get
        {
            var d = DateTime.UtcNow - LastHeard;
            if (d.TotalSeconds < 60) return $"{Math.Max(0, (int)d.TotalSeconds)} 秒前";
            if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} 分前";
            if (d.TotalHours < 24) return $"{(int)d.TotalHours} 小时前";
            if (d.TotalDays < 30) return $"{(int)d.TotalDays} 天前";
            return LastHeard.ToLocalTime().ToString("yyyy-MM-dd");
        }
    }

    /// <summary>APRSlocus 同款台站（兼容旧版备注判定）。</summary>
    public bool IsAprsLocusStation
    {
        get
        {
            var to = (ToCall ?? "").ToUpperInvariant();
            if (to is "APALOC" or "APRSLOCUS" or "APOLOCUS") return true;
            return Comment?.Contains("APRSlocus", StringComparison.OrdinalIgnoreCase) == true ||
                   Call.Contains("APRSLOCUS", StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool IsIss
    {
        get
        {
            var c = BaseCall.ToUpperInvariant();
            return c is "RS0ISS" or "NA1SS" or "OR4ISS" ||
                   (Comment?.Contains("ARISS", StringComparison.OrdinalIgnoreCase) ?? false);
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? Call : $"{Call} · {Alias}";
}
