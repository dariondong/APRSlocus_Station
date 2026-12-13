using System.Globalization;
using System.Text.RegularExpressions;

namespace APRSlocus.Core.Aprs;

/// <summary>
/// APRS 1.0 / APRS-IS TNC2 报文解析器。
///
/// 支持：
///   * 非压缩位置（! = / @）与压缩位置（Base91）
///   * Mic-E（' `，纬度编码在目的呼号中）
///   * 消息 / ack / rej / 公告
///   * 气象（独立 `_` 包与位置包内嵌）
///   * 遥测 T# 与 PARM/UNIT/EQNS/BITS 定义
///   * 状态、对象、条目、第三方包（}）
///
/// 解析器是纯函数、线程安全、无分配的常量正则，可承受 APRS-IS 满速流量。
/// </summary>
public static class AprsParser
{
    private static readonly Regex NormalPositionRegex = new(
        @"^(\d{2})([0-9 ]{2}\.[0-9 ]{2})([NnSs])([/\\0-9A-Z])(\d{3})([0-9 ]{2}\.[0-9 ]{2})([EeWw])([\x21-\x7e])([\s\S]*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex MiceDestinationRegex = new(
        @"^[0-9A-Z]{3}[0-9L-Z]{3}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AltitudeRegex = new(
        @"/A=(-?\d{5,6})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CourseSpeedRegex = new(
        @"^\s*(\d{3})/(\d{2,3})(?![0-9])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex StatusTimeRegex = new(
        @"^\d{6}[zZhH/]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex LogRespRegex = new(
        @"#\s*logresp[:\s]*(\S+)\s+(unverified|verified)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TelemetryMetaRegex = new(
        @"^(PARM|UNIT|EQNS|BITS)[.,](.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> GenericToCalls = new(StringComparer.OrdinalIgnoreCase)
    {
        "APRS", "TCPIP", "TCPIP*", "BEACON", "MAIL", "RELAY", "WIDE", "TRACE", "ISS"
    };

    /// <summary>解析一条 TNC2 文本报文；无法识别时返回 null。</summary>
    public static AprsPacket? ParseTnc2(string? line, AprsChannel channel = AprsChannel.Internal, DateTime? receivedAt = null)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var raw = line.Trim('\0', '\r', '\n', ' ');
        if (raw.Length == 0 || raw[0] == '#') return null;

        var gt = raw.IndexOf('>');
        if (gt <= 0) return null;
        var source = raw[..gt].Trim();
        if (source.Length == 0) return null;

        var rest = raw[(gt + 1)..];
        var colon = rest.IndexOf(':');
        if (colon < 0) return null;
        var header = rest[..colon];
        var info = rest[(colon + 1)..];

        var parts = header.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0].Length == 0) return null;
        var destination = parts[0];
        var digis = new List<string>(Math.Max(0, parts.Length - 1));
        for (var i = 1; i < parts.Length; i++)
        {
            var d = parts[i].Trim();
            if (d.Length == 0) continue;
            digis.Add(d.TrimEnd('*'));
        }

        var path = digis.Count == 0 ? "" : string.Join(",", digis);
        var toCall = GenericToCalls.Contains(destination) || destination.Length < 4
            ? null
            : destination.ToUpperInvariant();

        // 第三方包（DTI }）：内层才是真正的报文；外层只记录转递者。
        string? relay = null;
        var depth = 0;
        while (info.Length > 0 && info[0] == '}' && depth < 3)
        {
            var inner = info[1..].TrimStart();
            var igt = inner.IndexOf('>');
            var icolon = igt > 0 ? inner.IndexOf(':', igt + 1) : -1;
            if (igt <= 0 || icolon < 0) break;
            relay ??= source;
            source = inner[..igt].Trim();
            var iheader = inner[(igt + 1)..icolon];
            var iparts = iheader.Split(',', StringSplitOptions.TrimEntries);
            if (iparts.Length == 0) break;
            destination = iparts[0];
            digis.Clear();
            for (var i = 1; i < iparts.Length; i++)
            {
                var d = iparts[i].Trim();
                if (d.Length > 0) digis.Add(d.TrimEnd('*'));
            }
            path = digis.Count == 0 ? "" : string.Join(",", digis);
            toCall = GenericToCalls.Contains(destination) ? null : destination.ToUpperInvariant();
            info = inner[(icolon + 1)..];
            depth++;
        }

        var packet = BuildPacket(raw, source, destination, digis, path, info, channel,
            receivedAt ?? DateTime.UtcNow, relay, toCall);
        return packet;
    }

    private static AprsPacket BuildPacket(
        string raw, string source, string destination, List<string> digis, string path,
        string info, AprsChannel channel, DateTime receivedAt, string? relay, string? toCall)
    {
        AprsPosition? position = null;
        AprsWeather? weather = null;
        AprsMessageInfo? message = null;
        AprsTelemetry? telemetry = null;
        string? statusText = null;
        string? objectName = null;
        bool? objectAlive = null;
        string? telemetryMetaKey = null;
        string? telemetryMetaPayload = null;
        var kind = AprsPacketKind.Unknown;

        var dti = info.Length > 0 ? info[0] : '\0';

        switch (dti)
        {
            case '!':
            case '=':
            case '/':
            case '@':
                kind = AprsPacketKind.Position;
                position = ParsePositionBody(info, null, false);
                if (position is not null && position.Comment is { Length: > 0 } c &&
                    (position.Symbol is "_" or "W" or "w" || LooksLikeWeather(c)))
                {
                    var wx = ParseWeather(c);
                    if (wx is not null)
                    {
                        weather = wx with { At = position.FixTime };
                        kind = AprsPacketKind.Weather;
                    }
                }
                break;

            case '\'':
            case '`':
                kind = AprsPacketKind.Position;
                position = ParsePositionBody(info, toCall, true);
                if (position is not null && position.Comment is { Length: > 0 } mc &&
                    (position.Symbol is "_" or "W" or "w" || LooksLikeWeather(mc)))
                {
                    var wx = ParseWeather(mc);
                    if (wx is not null)
                    {
                        weather = wx;
                        kind = AprsPacketKind.Weather;
                    }
                }
                break;

            case '_':
                kind = AprsPacketKind.Weather;
                weather = ParseWeatherInfo(info);
                break;

            case ':':
                kind = AprsPacketKind.Message;
                message = ParseMessage(info);
                if (message is not null)
                {
                    var mt = TelemetryMetaRegex.Match(message.Text);
                    if (mt.Success)
                    {
                        telemetryMetaKey = mt.Groups[1].Value.ToUpperInvariant();
                        telemetryMetaPayload = mt.Groups[2].Value.Trim();
                    }
                }
                break;

            case '>':
                kind = AprsPacketKind.Status;
                statusText = ExtractStatusText(info);
                break;

            case 'T':
                if (info.StartsWith("T#", StringComparison.Ordinal))
                {
                    kind = AprsPacketKind.Telemetry;
                    telemetry = ParseTelemetry(info, receivedAt);
                }
                break;

            case ';':
                kind = AprsPacketKind.Object;
                (objectName, objectAlive, position, weather) = ParseObject(info);
                break;

            case ')':
                kind = AprsPacketKind.Item;
                (objectName, objectAlive, position, weather) = ParseItem(info);
                break;

            case '?':
                kind = AprsPacketKind.Query;
                break;

            case '{':
                kind = AprsPacketKind.UserDefined;
                break;

            case '#':
                // Peet Bros 原始气象语句（部分老设备仍在使用）
                var pw = ParseWeatherInfo(info);
                if (pw is not null)
                {
                    kind = AprsPacketKind.Weather;
                    weather = pw;
                }
                break;
        }

        return new AprsPacket
        {
            RawLine = raw,
            Source = source,
            Destination = destination,
            Digipeaters = digis,
            Path = path,
            Info = info,
            ReceivedAt = receivedAt,
            Channel = channel,
            Relay = relay,
            Kind = kind,
            Position = position,
            Weather = weather,
            Message = message,
            StatusText = statusText,
            ObjectName = objectName,
            ObjectAlive = objectAlive,
            Telemetry = telemetry,
            TelemetryDefinitionKey = telemetryMetaKey,
            TelemetryDefinitionPayload = telemetryMetaPayload,
            ToCall = toCall
        };
    }

    // ─────────────────────────── 位置 ───────────────────────────

    /// <summary>解析信息字段中的位置（含 DTI 与可选时间戳）。</summary>
    public static AprsPosition? ParsePositionBody(string body, string? dest, bool micE)
    {
        if (body.Length == 0) return null;
        if (micE) return ParseMice(dest, body);

        var dti = body[0];
        if (dti is not ('!' or '=' or '/' or '@')) return null;

        var s = body[1..];
        DateTime? fixTime = null;
        if (dti is '/' or '@')
        {
            if (s.Length < 8) return null;
            fixTime = ParseFixTime(s[..7]);
            s = s[7..];
        }
        return ParsePositionCore(s, fixTime);
    }

    private static AprsPosition? ParsePositionCore(string s, DateTime? fixTime)
    {
        if (s.Length == 0) return null;
        // 压缩格式：首字符是符号表，非压缩首字符是纬度数字，不会冲突
        var compressed = TryParseCompressed(s, fixTime);
        if (compressed is not null) return compressed;
        return ParseUncompressed(s, fixTime);
    }

    private static AprsPosition? ParseUncompressed(string s, DateTime? fixTime)
    {
        var m = NormalPositionRegex.Match(s);
        if (!m.Success) return null;

        var latDeg = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var latMin = m.Groups[2].Value;
        var latDir = m.Groups[3].Value;
        var symbolTable = m.Groups[4].Value;
        var lonDeg = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture);
        var lonMin = m.Groups[6].Value;
        var lonDir = m.Groups[7].Value;
        var symbol = m.Groups[8].Value;
        var rawComment = m.Groups[9].Value;

        var ambLat = latMin.Count(c => c == ' ');
        var ambLon = lonMin.Count(c => c == ' ');
        if (ambLat != ambLon) return null;

        if (ambLat >= 4)
        {
            latMin = "30";
            lonMin = "30";
        }
        else if (ambLat > 0)
        {
            latMin = ReplaceFirstSpace(latMin);
            lonMin = ReplaceFirstSpace(lonMin);
        }

        if (latDeg > 89 || lonDeg > 179) return null;
        var lat = latDeg + double.Parse(latMin, CultureInfo.InvariantCulture) / 60.0;
        var lon = lonDeg + double.Parse(lonMin, CultureInfo.InvariantCulture) / 60.0;
        if (latDir is "S" or "s") lat = -lat;
        if (lonDir is "W" or "w") lon = -lon;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return null;

        var extras = ParseExtras(rawComment);
        return new AprsPosition(lat, lon, symbol, symbolTable, extras.Comment,
            extras.SpeedKmh, extras.Course, extras.AltitudeMeters, ambLat,
            "uncompressed", fixTime);
    }

    private static string ReplaceFirstSpace(string value)
    {
        var idx = value.IndexOf(' ');
        return idx < 0 ? value : value[..idx] + "5" + value[(idx + 1)..];
    }

    private static AprsPosition? TryParseCompressed(string s, DateTime? fixTime)
    {
        if (s.Length < 13) return null;
        var c = s[..13];
        var table = c[0];
        if (table != '/' && table != '\\' && !(table >= 'A' && table <= 'Z') && !(table >= 'a' && table <= 'j'))
            return null;
        for (var i = 1; i < 9; i++)
        {
            var ch = c[i];
            if (ch < 0x21 || ch > 0x7B) return null;
        }
        for (var i = 9; i < 13; i++)
        {
            var ch = c[i];
            if (ch < 0x20 || ch > 0x7B) return null;
        }

        var latVal = Base91Decode(c, 1, 4);
        var lonVal = Base91Decode(c, 5, 4);
        if (latVal < 0 || lonVal < 0) return null;
        var lat = 90.0 - latVal / 380926.0;
        var lon = -180.0 + lonVal / 190463.0;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return null;

        var c1 = c[10] - 33;
        var s1 = c[11] - 33;
        var ctype = c[12] - 33;

        double? course = null, speed = null, alt = null;
        if (c1 != -1 && s1 != -1)
        {
            if ((ctype & 0x18) == 0x10)
            {
                alt = Math.Pow(1.002, c1 * 91 + s1) * 0.3048;
            }
            else if (c1 is >= 0 and <= 89)
            {
                course = c1 == 0 ? 360.0 : c1 * 4.0;
                speed = (Math.Pow(1.08, s1) - 1) * 1.852;
            }
        }

        var comment = s.Length > 13 ? s[13..].Trim() : null;
        var extras = ParseExtras(comment ?? "");
        if (extras.SpeedKmh is not null) speed ??= extras.SpeedKmh;
        if (extras.Course is not null) course ??= extras.Course;
        if (extras.AltitudeMeters is not null) alt ??= extras.AltitudeMeters;

        return new AprsPosition(lat, lon, c[9].ToString(), table.ToString(),
            extras.Comment, speed, course, alt, 0, "compressed", fixTime);
    }

    private static int Base91Decode(string s, int start, int length)
    {
        var n = 0;
        for (var i = start; i < start + length; i++)
        {
            var ch = s[i];
            if (ch < 0x21 || ch > 0x7B) return -1;
            n = n * 91 + (ch - 33);
        }
        return n;
    }

    // ─────────────────────────── Mic-E ───────────────────────────

    /// <summary>Mic-E 解码（对齐 APRS101 / direwolf）。</summary>
    public static AprsPosition? ParseMice(string? destRaw, string body)
    {
        if (string.IsNullOrEmpty(destRaw) || body.Length < 9) return null;
        var dest = destRaw.Split('-')[0].ToUpperInvariant();
        if (dest.Length != 6 || !MiceDestinationRegex.IsMatch(dest)) return null;

        var info = body[1..];
        if (info.Length < 8) return null;

        var digits = new char[6];
        for (var i = 0; i < 6; i++)
        {
            var ch = dest[i];
            var o = (int)ch;
            if (ch is 'K' or 'L' or 'Z') digits[i] = ' ';
            else if (o > 76) digits[i] = (char)(o - 32);
            else if (o > 57) digits[i] = (char)(o - 17);
            else digits[i] = ch;
        }

        var amb = 0;
        for (var i = 5; i >= 0 && digits[i] == ' '; i--) amb++;
        var d = (char[])digits.Clone();
        if (amb > 0)
        {
            if (amb >= 4) d[2] = '3';
            else d[6 - amb] = '5';
        }
        var dstr = new string(d);
        var latMinStr = $"{dstr[2]}{dstr[3]}.{dstr[4]}{dstr[5]}".Replace(' ', '0');
        if (!double.TryParse(latMinStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var latMin))
            return null;
        if (!int.TryParse(dstr[..2].Trim(), out var latDeg)) return null;
        var lat = latDeg + latMin / 60.0;
        if (dest[3] <= 'L') lat = -lat;

        var lon = (double)(info[0] - 28);
        if (dest[4] >= 'P') lon += 100;
        if (lon is >= 180 and <= 189) lon -= 80;
        if (lon is >= 190 and <= 199) lon -= 190;

        var lonMin = (double)(info[1] - 28);
        if (lonMin >= 60) lonMin -= 60;
        lonMin += (info[2] - 28) / 100.0;

        lonMin = amb switch
        {
            4 => 30,
            3 => (Math.Floor(lonMin / 10) + 0.5) * 10,
            2 => Math.Floor(lonMin) + 0.5,
            1 => (Math.Floor(lonMin * 10) + 0.5) / 10.0,
            _ => lonMin
        };

        lon += lonMin / 60.0;
        if (dest[5] >= 'P') lon = -lon;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return null;

        var speed = (info[3] - 28) * 10.0;
        var course = (double)(info[4] - 28);
        var q = Math.Floor(course / 10);
        course -= q * 10;
        course = course * 100 + (info[5] - 28);
        speed += q;
        if (speed >= 800) speed -= 800;
        if (course >= 400) course -= 400;
        speed *= 1.852; // knots → km/h

        var symbol = info[6].ToString();
        var symbolTable = info[7].ToString();
        var rest = info.Length > 8 ? info[8..] : "";

        // Mic-E 遥测前缀：' + 10 hex / ` + 4 hex
        if (rest.Length > 1 && (rest[0] == '\'' || rest[0] == '`'))
        {
            var want = rest[0] == '\'' ? 10 : 4;
            if (rest.Length >= want + 1 &&
                rest.AsSpan(1, want).ToString().All(Uri.IsHexDigit))
            {
                rest = rest[(want + 1)..];
            }
        }
        // 能力标志字节：] 或 } 及其后的 Mic-E 自定义消息（如 ]"5H}）不属于可读备注
        if (rest.Length > 0 && (rest[0] == ']' || rest[0] == '}'))
        {
            rest = rest[1..];
            var close = rest.IndexOf('}');
            if (close is >= 1 and <= 4) rest = rest[(close + 1)..];
        }

        return new AprsPosition(lat, lon, symbol, symbolTable,
            string.IsNullOrWhiteSpace(rest) ? null : rest.Trim(),
            speed, course, null, amb, "mic-e", null);
    }

    // ─────────────────────────── 备注附加字段 ───────────────────────────

    private sealed record Extras(string? Comment, double? SpeedKmh, double? Course, double? AltitudeMeters);

    private static Extras ParseExtras(string comment)
    {
        var body = comment;
        double? alt = null;
        var am = AltitudeRegex.Match(body);
        if (am.Success && int.TryParse(am.Groups[1].Value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var ft))
        {
            alt = ft * 0.3048;
            body = body.Remove(am.Index, am.Length);
        }

        double? course = null, speed = null;
        var cm = CourseSpeedRegex.Match(body);
        if (cm.Success)
        {
            var c = int.Parse(cm.Groups[1].Value, CultureInfo.InvariantCulture);
            var sp = int.Parse(cm.Groups[2].Value, CultureInfo.InvariantCulture);
            if (c is >= 1 and <= 360) course = c;
            if (sp != 0) speed = sp * 1.852;
            body = body.Remove(cm.Index, cm.Length);
        }

        var s = body.Trim();
        return new Extras(s.Length == 0 ? null : s, speed, course, alt);
    }

    // ─────────────────────────── 时间 ───────────────────────────

    /// <summary>解析 7 字符 APRS 时间戳，统一返回 UTC；失败返回 null。</summary>
    public static DateTime? ParseFixTime(string t)
    {
        if (t.Length != 7) return null;
        var now = DateTime.UtcNow;
        var kind = t[6];
        if (!int.TryParse(t[..2], out var a) ||
            !int.TryParse(t[2..4], out var b) ||
            !int.TryParse(t[4..6], out var c))
            return null;

        if (kind is 'z' or 'Z')
        {
            if (a is < 1 or > 31 || b > 23 || c > 59) return null;
            var dt = SafeUtc(now.Year, now.Month, a, b, c);
            if (dt is null) return null;
            if (dt.Value > now.AddHours(12)) dt = SafeUtc(now.Year, now.Month - 1, a, b, c);
            return dt;
        }
        if (kind is 'h' or 'H')
        {
            if (a > 23 || b > 59 || c > 59) return null;
            return SafeUtc(now.Year, now.Month, now.Day, a, b, c);
        }
        if (kind == '/')
        {
            if (a is < 1 or > 31 || b > 23 || c > 59) return null;
            var dt = SafeUtc(now.Year, now.Month, a, b, c);
            return dt?.ToLocalTime().ToUniversalTime();
        }
        return null;
    }

    private static DateTime? SafeUtc(int year, int month, int day, int hour, int minute, int second = 0)
    {
        try
        {
            return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    // ─────────────────────────── 消息 ───────────────────────────

    private static AprsMessageInfo? ParseMessage(string info)
    {
        // :ADDRESSEE:text{id   (addressee 固定 9 字符)
        if (info.Length < 11 || info[0] != ':') return null;
        var addressee = info.Substring(1, 9).Trim();
        if (addressee.Length == 0) return null;
        var text = info[11..];

        string? id = null;
        var requiresAck = false;
        var brace = text.LastIndexOf('{');
        if (brace >= 0)
        {
            var suffix = text[(brace + 1)..];
            text = text[..brace].TrimEnd();
            var end = 0;
            while (end < suffix.Length && end < 5 && char.IsLetterOrDigit(suffix[end])) end++;
            if (end > 0)
            {
                id = suffix[..end];
                requiresAck = end >= suffix.Length || suffix[end] != '_';
            }
        }

        text = text.Trim();
        var kind = AprsMessageKind.Normal;
        string? ackId = null;

        if (text.StartsWith("ack", StringComparison.OrdinalIgnoreCase))
        {
            kind = AprsMessageKind.Ack;
            ackId = text[3..].Trim();
        }
        else if (text.StartsWith("rej", StringComparison.OrdinalIgnoreCase))
        {
            kind = AprsMessageKind.Reject;
            ackId = text[3..].Trim();
        }
        else if (addressee.StartsWith("BLN", StringComparison.OrdinalIgnoreCase))
        {
            kind = AprsMessageKind.Bulletin;
        }

        return new AprsMessageInfo(addressee, text, id, requiresAck, kind, ackId);
    }

    // ─────────────────────────── 状态 ───────────────────────────

    public static string? ExtractStatusText(string info)
    {
        if (info.Length == 0 || info[0] != '>') return null;
        var t = info[1..];
        if (StatusTimeRegex.IsMatch(t)) t = t[7..];
        t = t.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.Length == 0 ? null : t;
    }

    // ─────────────────────────── 气象 ───────────────────────────

    private static bool LooksLikeWeather(string? comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) return false;
        var s = comment.TrimStart();
        if (s.StartsWith("_")) s = s[1..];
        // 典型气象备注：ddd/sss 后跟 g/t/r/p/P/h/b/s/L 字段，或直接以字段开头
        return Regex.IsMatch(s, @"^(\d{3}/\d{2,3})?([gtrpPhbsL][-]?\d{2,5}){2,}");
    }

    private static AprsWeather? ParseWeatherInfo(string info)
    {
        if (info.Length == 0) return null;
        var body = info[0] == '_' ? info[1..] : info;
        DateTime? at = null;
        if (body.Length >= 8 && StatusTimeRegex.IsMatch(body))
        {
            at = ParseFixTime(body[..7]);
            body = body[7..];
        }
        var wx = ParseWeather(body);
        return wx is null ? null : wx with { At = at };
    }

    /// <summary>
    /// 从位置备注或 `_` 气象包体解析气象字段。
    /// 只有当至少识别出两个气象字段时才认为有效，避免把普通备注误判成气象。
    /// </summary>
    public static AprsWeather? ParseWeather(string? comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) return null;
        var s = comment.Trim();
        if (s.StartsWith("_")) s = s[1..];

        double? windDir = null, windSpeed = null, gust = null;
        double? tempF = null, rain1 = null, rain24 = null, rainToday = null;
        double? humidity = null, pressure = null, snow = null, luminosity = null;

        var wind = Regex.Match(s, @"^\s*(\d{3})/(\d{2,3})");
        if (wind.Success)
        {
            windDir = double.Parse(wind.Groups[1].Value, CultureInfo.InvariantCulture);
            windSpeed = double.Parse(wind.Groups[2].Value, CultureInfo.InvariantCulture) * 1.609344;
        }

        var fields = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch is not ('g' or 't' or 'r' or 'p' or 'P' or 'h' or 'b' or 's' or 'L')) continue;
            if (i + 1 >= s.Length) continue;
            var sign = 0;
            if (s[i + 1] == '-') sign = 1;
            var start = i + 1 + sign;
            var end = start;
            while (end < s.Length && char.IsDigit(s[end]) && end - start < 5) end++;
            if (end == start) continue;
            var raw = int.Parse(s[start..end], CultureInfo.InvariantCulture);
            var value = sign == 1 ? -raw : raw;

            switch (ch)
            {
                case 'g':
                    gust = value * 1.609344;
                    fields++;
                    break;
                case 't':
                    tempF = value;
                    fields++;
                    break;
                case 'r':
                    rain1 = value * 0.254;
                    fields++;
                    break;
                case 'p':
                    rain24 = value * 0.254;
                    fields++;
                    break;
                case 'P':
                    rainToday = value * 0.254;
                    fields++;
                    break;
                case 'h':
                    if (value is >= 0 and <= 100) humidity = value;
                    fields++;
                    break;
                case 'b':
                    // APRS101：低于 800 hPa 时 b=压力×10；否则 b=10000+压力×10
                    if (value >= 10000) pressure = (value - 10000) / 10.0;
                    else if (value >= 1000) pressure = value / 10.0;
                    else if (value is > 800 and < 1100) pressure = value;
                    fields++;
                    break;
                case 's':
                    snow = value * 25.4;
                    fields++;
                    break;
                case 'L':
                    luminosity = value;
                    fields++;
                    break;
            }
            i = end - 1;
        }

        if (fields < 2 && (windDir is null || fields < 1)) return null;
        if (fields == 0 && windDir is null) return null;

        return new AprsWeather
        {
            WindDirection = windDir,
            WindSpeedKmh = windSpeed,
            WindGustKmh = gust,
            TemperatureC = tempF is null ? null : (tempF.Value - 32.0) * 5.0 / 9.0,
            RainLastHourMm = rain1,
            RainLast24HoursMm = rain24,
            RainSinceMidnightMm = rainToday,
            HumidityPercent = humidity,
            PressureHpa = pressure,
            SnowMm = snow,
            Luminosity = luminosity
        };
    }

    // ─────────────────────────── 遥测 ───────────────────────────

    public static AprsTelemetry? ParseTelemetry(string info, DateTime? at = null)
    {
        if (!info.StartsWith("T#", StringComparison.Ordinal)) return null;
        var rest = info[2..].Trim();
        if (rest.Length == 0) return null;

        var seq = "";
        if (rest.Length >= 3)
        {
            seq = rest[..3];
            rest = rest[3..];
        }
        if (rest.StartsWith(',')) rest = rest[1..];

        var parts = rest.Split(',', StringSplitOptions.TrimEntries);
        var analog = new List<double>(5);
        var i = 0;
        while (i < parts.Length && analog.Count < 5)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) break;
            analog.Add(v);
            i++;
        }

        var bits = Array.Empty<bool>();
        if (i < parts.Length)
        {
            var b = new string(parts[i].Where(c => c is '0' or '1').ToArray());
            if (b.Length >= 8)
            {
                bits = new bool[8];
                for (var j = 0; j < 8; j++) bits[j] = b[j] == '1';
            }
        }

        if (analog.Count == 0 && bits.Length == 0) return null;
        return new AprsTelemetry
        {
            Sequence = seq,
            Analog = analog,
            Bits = bits,
            At = at ?? DateTime.UtcNow
        };
    }

    // ─────────────────────────── 对象 / 条目 ───────────────────────────

    private static (string? Name, bool? Alive, AprsPosition? Position, AprsWeather? Weather) ParseObject(string info)
    {
        // ;NAME..... * DDHHMMz <position>
        if (info.Length < 18) return (null, null, null, null);
        var name = info.Substring(1, 9).TrimEnd();
        var alive = info[10] == '*';
        var time = ParseFixTime(info.Substring(11, 7));
        var rest = info[18..];
        var pos = ParsePositionCore(rest, time);
        var wx = pos?.Comment is { Length: > 0 } c ? ParseWeather(c) : null;
        return (name, alive, pos, wx);
    }

    private static (string? Name, bool? Alive, AprsPosition? Position, AprsWeather? Weather) ParseItem(string info)
    {
        // )NAME!<position>  /  )NAME_<position>
        if (info.Length < 5) return (null, null, null, null);
        for (var nameLen = 3; nameLen <= 9 && nameLen + 2 < info.Length; nameLen++)
        {
            var aliveChar = info[1 + nameLen];
            if (aliveChar is not ('!' or '_')) continue;
            var rest = info[(2 + nameLen)..];
            var pos = ParsePositionCore(rest, null);
            if (pos is null) continue;
            var name = info.Substring(1, nameLen).TrimEnd();
            var wx = pos.Comment is { Length: > 0 } c ? ParseWeather(c) : null;
            return (name, aliveChar == '!', pos, wx);
        }
        return (null, null, null, null);
    }

    // ─────────────────────────── 服务器消息 ───────────────────────────

    public static bool TryParseLogResp(string line, out string callsign, out bool verified) =>
        AprsPasscode.TryParseLogResp(line, out callsign, out verified);

    public static bool TryParseLogRespRegex(string line, out string callsign, out bool verified)
    {
        callsign = "";
        verified = false;
        var m = LogRespRegex.Match(line);
        if (!m.Success) return false;
        callsign = m.Groups[1].Value;
        verified = m.Groups[2].Value.Equals("verified", StringComparison.OrdinalIgnoreCase);
        return true;
    }
}
