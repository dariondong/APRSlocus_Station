using System.Globalization;

namespace APRSlocus.Core.Nmea;

public readonly record struct NmeaFix(
    double Latitude,
    double Longitude,
    double? AltitudeMeters,
    double? SpeedKmh,
    double? Course,
    int Satellites,
    DateTime UtcTime,
    bool Valid);

/// <summary>NMEA 0183 GPS 解析（GGA / RMC / GLL）。</summary>
public static class NmeaParser
{
    public static bool TryParse(string? line, out NmeaFix fix)
    {
        fix = default;
        if (string.IsNullOrWhiteSpace(line)) return false;
        line = line.Trim();
        if (!line.StartsWith("$", StringComparison.Ordinal)) return false;

        var star = line.IndexOf('*');
        string payload;
        if (star > 0)
        {
            payload = line[1..star];
            if (star + 2 < line.Length)
            {
                var expect = line.Substring(star + 1, 2);
                if (byte.TryParse(expect, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cs) &&
                    Checksum(payload) != cs) return false;
            }
        }
        else payload = line[1..];

        var f = payload.Split(',');
        if (f.Length < 6) return false;
        var type = f[0];

        switch (type)
        {
            case "GPGGA":
            case "GNGGA":
            case "GLGGA":
                return ParseGga(f, out fix);
            case "GPRMC":
            case "GNRMC":
            case "GLRMC":
                return ParseRmc(f, out fix);
            case "GPGLL":
            case "GNGLL":
            case "GLGLL":
                return ParseGll(f, out fix);
            default:
                return false;
        }
    }

    private static bool ParseGga(string[] f, out NmeaFix fix)
    {
        fix = default;
        if (f.Length < 10) return false;
        if (!TryParseLatLon(f[2], f[3], f[4], f[5], out var lat, out var lon)) return false;
        var quality = ParseInt(f[6]);
        if (quality <= 0) return false;
        var sats = ParseInt(f[7]);
        double? alt = double.TryParse(f[9], NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ? a : (double?)null;
        fix = new NmeaFix(lat, lon, alt, null, null, sats, ParseTime(f[1]), true);
        return true;
    }

    private static bool ParseRmc(string[] f, out NmeaFix fix)
    {
        fix = default;
        if (f.Length < 10) return false;
        if (!string.Equals(f[2], "A", StringComparison.OrdinalIgnoreCase)) return false;
        if (!TryParseLatLon(f[3], f[4], f[5], f[6], out var lat, out var lon)) return false;
        var speed = double.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out var kn)
            ? kn * 1.852 : (double?)null;
        var course = double.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : (double?)null;
        fix = new NmeaFix(lat, lon, null, speed, course, 0, ParseTime(f[1] + f[9]), true);
        return true;
    }

    private static bool ParseGll(string[] f, out NmeaFix fix)
    {
        fix = default;
        if (f.Length < 7) return false;
        if (!TryParseLatLon(f[1], f[2], f[3], f[4], out var lat, out var lon)) return false;
        fix = new NmeaFix(lat, lon, null, null, null, 0, ParseTime(f[5]), true);
        return true;
    }

    private static bool TryParseLatLon(string latRaw, string ns, string lonRaw, string ew,
        out double lat, out double lon)
    {
        lat = lon = 0;
        if (!TryParseCoord(latRaw, true, out lat)) return false;
        if (!TryParseCoord(lonRaw, false, out lon)) return false;
        if (ns.Equals("S", StringComparison.OrdinalIgnoreCase)) lat = -lat;
        if (ew.Equals("W", StringComparison.OrdinalIgnoreCase)) lon = -lon;
        return lat is >= -90 and <= 90 && lon is >= -180 and <= 180;
    }

    private static bool TryParseCoord(string raw, bool isLat, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return false;
        var degDigits = isLat ? 2 : 3;
        if (raw.Length < degDigits + 2) return false;
        var deg = Math.Floor(v / 100);
        var min = v - deg * 100;
        value = deg + min / 60.0;
        return true;
    }

    private static DateTime ParseTime(string raw)
    {
        if (raw.Length >= 6 &&
            int.TryParse(raw[..2], out var h) &&
            int.TryParse(raw[2..4], out var m) &&
            int.TryParse(raw[4..6], out var s))
        {
            var now = DateTime.UtcNow;
            try
            {
                var dt = new DateTime(now.Year, now.Month, now.Day, h, m, Math.Min(59, s), DateTimeKind.Utc);
                if (dt > now.AddHours(12)) dt = dt.AddDays(-1);
                return dt;
            }
            catch { }
        }
        return DateTime.UtcNow;
    }

    private static int ParseInt(string s) => int.TryParse(s, out var v) ? v : 0;

    private static byte Checksum(string payload)
    {
        byte cs = 0;
        foreach (var c in payload) cs ^= (byte)c;
        return cs;
    }
}
