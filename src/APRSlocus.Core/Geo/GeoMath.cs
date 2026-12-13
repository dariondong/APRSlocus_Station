namespace APRSlocus.Core.Geo;

/// <summary>WGS-84 坐标（十进制度）。</summary>
public readonly record struct LatLon(double Latitude, double Longitude)
{
    public bool IsValid => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
    public override string ToString() => $"{Latitude:F5}, {Longitude:F5}";
}

public static class GeoMath
{
    public const double EarthRadiusKm = 6371.0088;

    public static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
    public static double ToDegrees(double radians) => radians * 180.0 / Math.PI;

    /// <summary>Haversine 距离，公里。</summary>
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
    }

    /// <summary>从 (lat1,lon1) 看向 (lat2,lon2) 的初始方位角，0-360°。</summary>
    public static double Bearing(double lat1, double lon1, double lat2, double lon2)
    {
        var p1 = ToRadians(lat1);
        var p2 = ToRadians(lat2);
        var dl = ToRadians(lon2 - lon1);
        var y = Math.Sin(dl) * Math.Cos(p2);
        var x = Math.Cos(p1) * Math.Sin(p2) - Math.Sin(p1) * Math.Cos(p2) * Math.Cos(dl);
        return (ToDegrees(Math.Atan2(y, x)) + 360.0) % 360.0;
    }

    /// <summary>由起点、方位角、距离求终点。</summary>
    public static LatLon Destination(double lat, double lon, double bearingDeg, double distanceKm)
    {
        var p1 = ToRadians(lat);
        var l1 = ToRadians(lon);
        var a = distanceKm / EarthRadiusKm;
        var b = ToRadians(bearingDeg);
        var p2 = Math.Asin(Math.Sin(p1) * Math.Cos(a) + Math.Cos(p1) * Math.Sin(a) * Math.Cos(b));
        var l2 = l1 + Math.Atan2(Math.Sin(b) * Math.Sin(a) * Math.Cos(p1),
            Math.Cos(a) - Math.Sin(p1) * Math.Sin(p2));
        return new LatLon(ToDegrees(p2), NormalizeLon(ToDegrees(l2)));
    }

    public static double NormalizeLon(double lon)
    {
        while (lon > 180) lon -= 360;
        while (lon < -180) lon += 360;
        return lon;
    }

    /// <summary>Maidenhead 网格定位（6 位）。</summary>
    public static string Maidenhead(double lat, double lon)
    {
        lon += 180.0;
        lat += 90.0;
        if (lon < 0 || lon >= 360 || lat < 0 || lat >= 180) return "--";
        var a = (int)(lon / 20);
        var b = (int)(lat / 10);
        var c = (int)((lon % 20) / 2);
        var d = (int)(lat % 10);
        var e = (int)((lon % 2) * 12);
        var f = (int)((lat % 1) * 24);
        return $"{(char)('A' + a)}{(char)('A' + b)}{c}{d}{(char)('a' + e)}{(char)('a' + f)}";
    }

    /// <summary>格式化经纬度为 APRS 非压缩位置（DDMM.mmN/DDDMM.mmW）。</summary>
    public static string ToAprsUncompressed(double lat, double lon, int ambiguity = 0)
    {
        ambiguity = Math.Clamp(ambiguity, 0, 4);
        var latAbs = Math.Abs(lat);
        var lonAbs = Math.Abs(lon);
        var latDeg = (int)latAbs;
        var latMin = (latAbs - latDeg) * 60.0;
        var lonDeg = (int)lonAbs;
        var lonMin = (lonAbs - lonDeg) * 60.0;

        string latStr = $"{latDeg:00}{latMin:00.00}";
        string lonStr = $"{lonDeg:000}{lonMin:00.00}";
        // 模糊位：把最低有效位替换成空格
        if (ambiguity > 0)
        {
            var chars = latStr.ToCharArray();
            for (var i = 0; i < ambiguity && i < 4; i++) chars[chars.Length - 1 - i] = ' ';
            latStr = new string(chars);
            chars = lonStr.ToCharArray();
            for (var i = 0; i < ambiguity && i < 4; i++) chars[chars.Length - 1 - i] = ' ';
            lonStr = new string(chars);
        }
        var ns = lat >= 0 ? 'N' : 'S';
        var ew = lon >= 0 ? 'E' : 'W';
        return $"{latStr}{ns}/{lonStr}{ew}";
    }
}

/// <summary>WGS-84 ↔ GCJ-02 ↔ BD-09 坐标转换（国内地图对齐用）。</summary>
public static class ChinaCoordinates
{
    private const double A = 6378245.0;
    private const double EE = 0.00669342162296594323;
    private const double XPi = Math.PI * 3000.0 / 180.0;

    private static bool OutOfChina(double lat, double lon) =>
        lon < 72.004 || lon > 137.8347 || lat < 0.8293 || lat > 55.8271;

    private static double TransformLat(double x, double y)
    {
        var ret = -100.0 + 2.0 * x + 3.0 * y + 0.2 * y * y + 0.1 * x * y + 0.2 * Math.Sqrt(Math.Abs(x));
        ret += (20.0 * Math.Sin(6.0 * x * Math.PI) + 20.0 * Math.Sin(2.0 * x * Math.PI)) * 2.0 / 3.0;
        ret += (20.0 * Math.Sin(y * Math.PI) + 40.0 * Math.Sin(y / 3.0 * Math.PI)) * 2.0 / 3.0;
        ret += (160.0 * Math.Sin(y / 12.0 * Math.PI) + 320 * Math.Sin(y * Math.PI / 30.0)) * 2.0 / 3.0;
        return ret;
    }

    private static double TransformLon(double x, double y)
    {
        var ret = 300.0 + x + 2.0 * y + 0.1 * x * x + 0.1 * x * y + 0.1 * Math.Sqrt(Math.Abs(x));
        ret += (20.0 * Math.Sin(6.0 * x * Math.PI) + 20.0 * Math.Sin(2.0 * x * Math.PI)) * 2.0 / 3.0;
        ret += (20.0 * Math.Sin(x * Math.PI) + 40.0 * Math.Sin(x / 3.0 * Math.PI)) * 2.0 / 3.0;
        ret += (150.0 * Math.Sin(x / 12.0 * Math.PI) + 300.0 * Math.Sin(x / 30.0 * Math.PI)) * 2.0 / 3.0;
        return ret;
    }

    public static LatLon Wgs84ToGcj02(double lat, double lon)
    {
        if (OutOfChina(lat, lon)) return new LatLon(lat, lon);
        var dLat = TransformLat(lon - 105.0, lat - 35.0);
        var dLon = TransformLon(lon - 105.0, lat - 35.0);
        var radLat = lat / 180.0 * Math.PI;
        var magic = Math.Sin(radLat);
        magic = 1 - EE * magic * magic;
        var sqrtMagic = Math.Sqrt(magic);
        dLat = dLat * 180.0 / ((A * (1 - EE)) / (magic * sqrtMagic) * Math.PI);
        dLon = dLon * 180.0 / (A / sqrtMagic * Math.Cos(radLat) * Math.PI);
        return new LatLon(lat + dLat, lon + dLon);
    }

    public static LatLon Gcj02ToWgs84(double lat, double lon)
    {
        if (OutOfChina(lat, lon)) return new LatLon(lat, lon);
        var gcj = Wgs84ToGcj02(lat, lon);
        return new LatLon(lat * 2 - gcj.Latitude, lon * 2 - gcj.Longitude);
    }

    public static LatLon Gcj02ToBd09(double lat, double lon)
    {
        var z = Math.Sqrt(lon * lon + lat * lat) + 0.00002 * Math.Sin(lat * XPi);
        var theta = Math.Atan2(lat, lon) + 0.000003 * Math.Cos(lon * XPi);
        return new LatLon(z * Math.Sin(theta) + 0.006, z * Math.Cos(theta) + 0.0065);
    }

    public static LatLon Bd09ToGcj02(double lat, double lon)
    {
        var x = lon - 0.0065;
        var y = lat - 0.006;
        var z = Math.Sqrt(x * x + y * y) - 0.00002 * Math.Sin(y * XPi);
        var theta = Math.Atan2(y, x) - 0.000003 * Math.Cos(x * XPi);
        return new LatLon(z * Math.Sin(theta), z * Math.Cos(theta));
    }
}
