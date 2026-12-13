using APRSlocus.Core.Aprs;
using APRSlocus.Core.Geo;

namespace APRSlocus.Core.Beacon;

public sealed class BeaconSettings
{
    public string Callsign { get; set; } = "";
    public string Destination { get; set; } = "APALOC";
    public string Path { get; set; } = "WIDE1-1,WIDE2-1";
    public string SymbolTable { get; set; } = "/";
    public string Symbol { get; set; } = ">";
    public string Comment { get; set; } = "APRSlocus Station";
    public bool IncludeSpeedCourse { get; set; } = true;
    public bool IncludeAltitude { get; set; } = true;
    public int Ambiguity { get; set; }
    public bool SmartBeaconing { get; set; } = true;
    public int FixedIntervalSeconds { get; set; } = 600;
    public double LowSpeedKmh { get; set; } = 5;
    public double HighSpeedKmh { get; set; } = 60;
    public int LowSpeedIntervalSeconds { get; set; } = 1800;
    public int HighSpeedIntervalSeconds { get; set; } = 60;
    public double TurnSlope { get; set; } = 28;
    public int TurnMinSeconds { get; set; } = 10;
}

/// <summary>
/// APRS 信标生成 + SmartBeaconing（与 Dire Wolf/APRS 社区参数一致）。
/// </summary>
public sealed class BeaconService
{
    private readonly object _sync = new();
    private DateTime _lastBeacon = DateTime.MinValue;
    private double _lastLat;
    private double _lastLon;
    private double? _lastCourse;
    private DateTime _lastPositionTime = DateTime.MinValue;

    public BeaconSettings Settings { get; } = new();

    public bool TryBuildBeacon(
        double lat, double lon, double? speedKmh, double? course,
        double? altitudeMeters, DateTime now, out string? tnc2)
    {
        tnc2 = null;
        lock (_sync)
        {
            if (!ShouldSend(now, lat, lon, speedKmh, course)) return false;

            var amb = Math.Clamp(Settings.Ambiguity, 0, 4);
            var pos = GeoMath.ToAprsUncompressed(lat, lon, amb);
            var sb = new System.Text.StringBuilder(96);
            sb.Append(Settings.Callsign).Append('>').Append(Settings.Destination);
            if (!string.IsNullOrWhiteSpace(Settings.Path)) sb.Append(',').Append(Settings.Path);
            sb.Append(":!");
            sb.Append(pos);
            sb.Append(Settings.SymbolTable).Append(Settings.Symbol);

            if (Settings.IncludeSpeedCourse && speedKmh is > 0.5)
            {
                var knots = Math.Clamp((int)Math.Round(speedKmh.Value / 1.852), 0, 999);
                var crs = Math.Clamp((int)Math.Round(course ?? 0), 0, 360);
                sb.Append($"{crs:000}/{knots:000}");
            }
            if (Settings.IncludeAltitude && altitudeMeters is not null)
            {
                var feet = (int)Math.Round(altitudeMeters.Value / 0.3048);
                sb.Append($"/A={feet:000000}");
            }
            if (!string.IsNullOrWhiteSpace(Settings.Comment))
            {
                if (sb[^1] is not (' ' or '/')) sb.Append(' ');
                sb.Append(Settings.Comment);
            }

            tnc2 = sb.ToString();
            _lastBeacon = now;
            _lastLat = lat;
            _lastLon = lon;
            _lastCourse = course;
            _lastPositionTime = now;
            return true;
        }
    }

    private bool ShouldSend(DateTime now, double lat, double lon, double? speedKmh, double? course)
    {
        if (_lastBeacon == DateTime.MinValue) return true;
        var elapsed = (now - _lastBeacon).TotalSeconds;
        if (!Settings.SmartBeaconing)
            return elapsed >= Math.Max(10, Settings.FixedIntervalSeconds);

        var speed = speedKmh ?? 0;
        int interval;
        if (speed < Settings.LowSpeedKmh) interval = Settings.LowSpeedIntervalSeconds;
        else if (speed > Settings.HighSpeedKmh) interval = Settings.HighSpeedIntervalSeconds;
        else
        {
            var t = (speed - Settings.LowSpeedKmh) /
                    Math.Max(0.1, Settings.HighSpeedKmh - Settings.LowSpeedKmh);
            interval = (int)Math.Round(Settings.LowSpeedIntervalSeconds +
                                       (Settings.HighSpeedIntervalSeconds - Settings.LowSpeedIntervalSeconds) * t);
        }

        if (elapsed >= interval) return true;

        // 转向触发：转角 / 经过时间 ≥ turn slope（度/分钟），且距上次信标 ≥ turn min
        if (speed > Settings.LowSpeedKmh && course is not null && _lastCourse is not null && elapsed >= Settings.TurnMinSeconds)
        {
            var delta = Math.Abs(((course.Value - _lastCourse.Value + 540) % 360) - 180);
            var rate = delta / (elapsed / 60.0);
            if (rate >= Settings.TurnSlope) return true;
        }

        // 静止时位置变化极小，不额外触发
        return false;
    }

    public void ForceNext() => _lastBeacon = DateTime.MinValue;
}
