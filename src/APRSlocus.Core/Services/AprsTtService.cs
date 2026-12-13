using System.Text;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Geo;

namespace APRSlocus.Core.Services;

/// <summary>
/// APRStt 网关（子集）：
///   A…callsign…#   —— 双键编码呼号，生成 -12 的 APRS 台站
///   B2YYXX*        —— 以网关位置为原点的 2 位网格位置
///   B3YYYXXX*      —— 以网关位置为原点的 3 位网格位置
/// 其他格式保留为日志，不生成报文。
/// </summary>
public sealed class AprsTtService
{
    private readonly StringBuilder _digits = new();
    private DateTime _lastDigit = DateTime.MinValue;
    private string? _lastCall;

    public bool Enabled { get; set; }
    public string MyCall { get; set; } = "";
    public double? OriginLatitude { get; set; }
    public double? OriginLongitude { get; set; }
    public double GridKm { get; set; } = 1.609344;
    public Func<string, AprsChannel, Task<bool>>? SendAsync { get; set; }
    public event EventHandler<string>? PacketGenerated;
    public event EventHandler<string>? Log;
    public event EventHandler<string>? DigitsUpdated;

    public string LastDigits => _digits.ToString();
    public string? LastCall => _lastCall;

    public void ProcessDigit(char digit)
    {
        if (!Enabled) return;
        digit = char.ToUpperInvariant(digit);
        if (!(char.IsDigit(digit) || digit is 'A' or 'B' or 'C' or 'D' or '*' or '#')) return;

        var now = DateTime.UtcNow;
        if ((now - _lastDigit).TotalSeconds > 3) _digits.Clear();
        _lastDigit = now;
        _digits.Append(digit);
        if (_digits.Length > 64) _digits.Remove(0, _digits.Length - 64);
        DigitsUpdated?.Invoke(this, _digits.ToString());

        if (digit == '#')
        {
            var payload = _digits.ToString();
            _digits.Clear();
            TryCallsign(payload);
        }
        else if (digit == '*')
        {
            var payload = _digits.ToString();
            _digits.Clear();
            TryPosition(payload);
        }
    }

    private void TryCallsign(string payload)
    {
        // A + 双键呼号 + overlay + checksum + #
        var start = payload.IndexOf('A');
        if (start < 0) return;
        var body = payload[(start + 1)..].TrimEnd('#', '*');
        var tokens = DecodeTwoKey(body);
        if (tokens.Count < 3) return;

        // 末尾两位通常是 overlay / checksum；呼号最多 6 位
        var callLen = Math.Min(6, tokens.Count - 2);
        var call = string.Concat(tokens.Take(callLen));
        if (call.Length < 3) return;
        if (!call.All(c => char.IsLetterOrDigit(c))) return;

        _lastCall = call.ToUpperInvariant();
        Log?.Invoke(this, $"APRStt 呼号: {_lastCall}");
        _ = SendCallsignAsync(_lastCall);
    }

    private static List<string> DecodeTwoKey(string body)
    {
        var tokens = new List<string>();
        for (var i = 0; i < body.Length; i++)
        {
            var c = char.ToUpperInvariant(body[i]);
            if (c is >= '2' and <= '9' && i + 1 < body.Length &&
                char.ToUpperInvariant(body[i + 1]) is >= 'A' and <= 'D')
            {
                var letterIndex = char.ToUpperInvariant(body[i + 1]) - 'A';
                var letters = c switch
                {
                    '2' => "ABC",
                    '3' => "DEF",
                    '4' => "GHI",
                    '5' => "JKL",
                    '6' => "MNO",
                    '7' => "PQRS",
                    '8' => "TUV",
                    '9' => "WXYZ",
                    _ => ""
                };
                if (letterIndex < letters.Length) tokens.Add(letters[letterIndex].ToString());
                i++;
            }
            else if (char.IsDigit(c))
            {
                tokens.Add(c.ToString());
            }
        }
        return tokens;
    }

    private async Task SendCallsignAsync(string call)
    {
        if (OriginLatitude is null || OriginLongitude is null) return;
        await SendPositionAsync(call, OriginLatitude.Value, OriginLongitude.Value).ConfigureAwait(false);
    }

    private void TryPosition(string payload)
    {
        var start = payload.IndexOf('B');
        if (start < 0) return;
        var body = payload[(start + 1)..].TrimEnd('*', '#');
        if (body.Length < 3) return;

        var kind = body[0];
        var digits = new string(body.Skip(1).Where(char.IsDigit).ToArray());
        if (OriginLatitude is null || OriginLongitude is null) return;

        var originLat = OriginLatitude.Value;
        var originLon = OriginLongitude.Value;

        if (kind == '2' && digits.Length >= 4)
        {
            var yy = int.Parse(digits[..2]);
            var xx = int.Parse(digits.Substring(2, 2));
            var lat = originLat + (yy - 50) * GridKm / 111.0;
            var lon = originLon + (xx - 50) * GridKm / (111.0 * Math.Cos(GeoMath.ToRadians(originLat)));
            _ = SendPositionAsync(_lastCall ?? MyCall, lat, lon);
        }
        else if (kind == '3' && digits.Length >= 6)
        {
            var yyy = int.Parse(digits[..3]);
            var xxx = int.Parse(digits.Substring(3, 3));
            var lat = originLat + (yyy - 500) * GridKm / 10.0 / 111.0;
            var lon = originLon + (xxx - 500) * GridKm / 10.0 / (111.0 * Math.Cos(GeoMath.ToRadians(originLat)));
            _ = SendPositionAsync(_lastCall ?? MyCall, lat, lon);
        }
    }

    private async Task SendPositionAsync(string call, double lat, double lon)
    {
        if (string.IsNullOrWhiteSpace(call) || SendAsync is null) return;
        var baseCall = call.Contains('-') ? call : call + "-12";
        var pos = GeoMath.ToAprsUncompressed(lat, lon);
        var line = $"{baseCall}>APRS:!{pos}#APRStt";
        var ok = await SendAsync(line, AprsChannel.Internal).ConfigureAwait(false);
        if (ok)
        {
            PacketGenerated?.Invoke(this, line);
            Log?.Invoke(this, "APRStt 发送: " + line);
        }
    }
}
