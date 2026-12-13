using System.Text;

namespace APRSlocus.Core.Aprs;

/// <summary>
/// APRS-IS passcode 生成器（WB4APR 算法）。仅用于登录 APRS-IS，
/// 不涉及任何加密用途。
/// </summary>
public static class AprsPasscode
{
    public static int Compute(string callsign)
    {
        if (string.IsNullOrWhiteSpace(callsign)) return -1;
        var call = callsign.Trim().ToUpperInvariant();
        var dash = call.IndexOf('-');
        if (dash >= 0) call = call[..dash];
        if (call.Length == 0) return -1;

        var hash = 0x73E2;
        for (var i = 0; i < call.Length; i += 2)
        {
            hash ^= call[i] << 8;
            if (i + 1 < call.Length) hash ^= call[i + 1];
        }
        return hash & 0x7FFF;
    }

    /// <summary>验证 passcode 是否与呼号匹配。</summary>
    public static bool Verify(string callsign, int passcode) =>
        Compute(callsign) == passcode;

    /// <summary>把 APRS-IS 登录响应拆成 (呼号, 是否验证通过)。</summary>
    public static bool TryParseLogResp(string line, out string callsign, out bool verified)
    {
        callsign = "";
        verified = false;
        if (!line.StartsWith("#", StringComparison.Ordinal)) return false;
        var idx = line.IndexOf("logresp", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return false;
        var parts = line[(idx + 7)..]
            .Trim()
            .TrimStart(':')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        callsign = parts[0];
        verified = parts[^1].Equals("verified", StringComparison.OrdinalIgnoreCase);
        return true;
    }
}

/// <summary>APRS-IS 服务器端过滤串构建器。</summary>
public static class AprsFilterBuilder
{
    /// <summary>
    /// 构建服务端过滤串。APRS-IS 的 filter 命令语法见
    /// http://www.aprs-is.net/javAPRSFilter.aspx
    /// </summary>
    public static string Build(double? lat, double? lon, int radiusKm, IEnumerable<string>? extra)
    {
        var sb = new StringBuilder();
        if (lat is not null && lon is not null)
        {
            // r/lat/lon/radius：以公里为单位的圆形范围
            sb.Append($"r/{lat.Value:F4}/{lon.Value:F4}/{Math.Clamp(radiusKm, 1, 4000)}");
        }
        if (extra is not null)
        {
            foreach (var e in extra)
            {
                var t = e.Trim();
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(t);
            }
        }
        return sb.ToString();
    }
}
