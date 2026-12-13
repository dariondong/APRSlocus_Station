using System.Text;
using System.Text.RegularExpressions;
using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Services;

public sealed class DigipeatedEventArgs : EventArgs
{
    public required string Input { get; init; }
    public required string Output { get; init; }
    public required AprsChannel Channel { get; init; }
    public string Reason { get; init; } = "";
}

/// <summary>
/// APRS 数字中继（WIDEn-N / 别名 / 显式呼号）。
/// 只在射频链路之间转发，不转发 APRS-IS 报文，也不会转发自己的发射。
/// </summary>
public sealed class DigipeaterService
{
    private static readonly Regex WideRegex = new(
        @"^(WIDE|TRACE|HOP)([1-7])-([1-7])$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly object _sync = new();
    private readonly Dictionary<string, DateTime> _history = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<DateTime> _rate = new();
    private DateTime _lastTx = DateTime.MinValue;

    public bool Enabled { get; set; }
    public string MyCall { get; set; } = "";
    public string Alias { get; set; } = "WIDE1";
    public int MaxHops { get; set; } = 2;
    public int DelayMs { get; set; } = 250;
    public int DupeSeconds { get; set; } = 30;
    public int RatePerMinute { get; set; } = 60;
    public Func<string, AprsChannel, Task<bool>>? SendAsync { get; set; }
    public event EventHandler<DigipeatedEventArgs>? Digipeated;
    public event EventHandler<string>? Log;

    /// <summary>检查并异步转发一条 TNC2 报文。</summary>
    public void Consider(string line, AprsChannel channel)
    {
        if (!Enabled || SendAsync is null) return;
        if (channel is AprsChannel.AprsIs or AprsChannel.Internal) return;
        if (string.IsNullOrWhiteSpace(MyCall)) return;

        var result = BuildDigipeated(line);
        if (result is null) return;

        _ = Task.Run(async () =>
        {
            try
            {
                if (DelayMs > 0) await Task.Delay(DelayMs).ConfigureAwait(false);
                var ok = await SendAsync(result, channel).ConfigureAwait(false);
                if (ok)
                {
                    Digipeated?.Invoke(this, new DigipeatedEventArgs
                    {
                        Input = line,
                        Output = result,
                        Channel = channel,
                        Reason = "WIDEn-N / alias"
                    });
                    Log?.Invoke(this, "转发: " + result);
                }
            }
            catch (Exception ex)
            {
                Log?.Invoke(this, "转发失败: " + ex.Message);
            }
        });
    }

    /// <summary>根据路径计算转发后的 TNC2；不转发时返回 null。</summary>
    public string? BuildDigipeated(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line[0] == '#') return null;
        var gt = line.IndexOf('>');
        var colon = gt > 0 ? line.IndexOf(':', gt + 1) : -1;
        if (gt <= 0 || colon < 0) return null;

        var source = line[..gt].Trim();
        if (string.Equals(source, MyCall, StringComparison.OrdinalIgnoreCase)) return null;

        var header = line[(gt + 1)..colon];
        var info = line[(colon + 1)..];
        var parts = header.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return null;

        var digis = parts.Skip(1)
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToList();
        if (digis.Count == 0) return null;

        var used = digis.Select(d => d.EndsWith('*')).ToArray();
        var names = digis.Select(d => d.TrimEnd('*')).ToArray();

        var firstUnused = Array.FindIndex(used, u => !u);
        if (firstUnused < 0) return null;
        // 已经由本机转发过一次，避免环路
        for (var i = 0; i < firstUnused; i++)
            if (used[i] && string.Equals(names[i], MyCall, StringComparison.OrdinalIgnoreCase))
                return null;
        var entry = names[firstUnused];
        if (entry.Contains("TCPIP", StringComparison.OrdinalIgnoreCase) ||
            entry.Contains("TCPXX", StringComparison.OrdinalIgnoreCase))
            return null;

        // 去重：source + destination + info，忽略路径
        var key = source + "|" + parts[0] + "|" + info;
        var now = DateTime.UtcNow;
        lock (_sync)
        {
            if (_history.TryGetValue(key, out var seen) && (now - seen).TotalSeconds < DupeSeconds)
                return null;

            while (_rate.Count > 0 && (now - _rate.Peek()).TotalMinutes >= 1) _rate.Dequeue();
            if (_rate.Count >= RatePerMinute) return null;

            _history[key] = now;
            _rate.Enqueue(now);
            if (_history.Count > 4000)
            {
                foreach (var old in _history.Where(kv => (now - kv.Value).TotalSeconds > DupeSeconds)
                             .Take(1000).Select(kv => kv.Key).ToArray())
                    _history.Remove(old);
            }
        }

        var outputNames = names.Select(n => n).ToArray();
        var outputUsed = used.Select(u => u).ToArray();

        // 显式使用我的呼号
        if (string.Equals(entry, MyCall, StringComparison.OrdinalIgnoreCase))
        {
            outputNames[firstUnused] = MyCall;
            outputUsed[firstUnused] = true;
            return BuildLine(source, parts[0], outputNames, outputUsed, info);
        }

        // 固定别名：WIDE1-1 / WIDE1 等，只转发一次
        var alias = Alias.Trim().ToUpperInvariant();
        var aliasBase = alias.Split('-')[0];
        var entryBase = entry.Split('-')[0].ToUpperInvariant();
        if (entryBase == aliasBase &&
            (aliasBase == "WIDE1" || aliasBase == "WIDE" || alias.Contains('-')))
        {
            outputNames[firstUnused] = MyCall;
            outputUsed[firstUnused] = true;
            return BuildLine(source, parts[0], outputNames, outputUsed, info);
        }

        // WIDEn-N
        var m = WideRegex.Match(entry);
        if (!m.Success) return null;
        var prefix = m.Groups[1].Value.ToUpperInvariant();
        var hops = int.Parse(m.Groups[3].Value);
        if (hops > Math.Max(1, MaxHops)) return null;

        if (hops == 1)
        {
            outputNames[firstUnused] = MyCall;
            outputUsed[firstUnused] = true;
            return BuildLine(source, parts[0], outputNames, outputUsed, info);
        }

        // 递减并在当前位置插入自己的呼号，保留后续未使用的中继
        if (names.Length < 8)
        {
            var listNames = outputNames.ToList();
            var listUsed = outputUsed.ToList();
            listNames[firstUnused] = $"{prefix}{m.Groups[2].Value}-{hops - 1}";
            listUsed[firstUnused] = false;
            listNames.Insert(firstUnused, MyCall);
            listUsed.Insert(firstUnused, true);
            return BuildLine(source, parts[0], listNames.ToArray(), listUsed.ToArray(), info);
        }

        // 路径已满：只递减，不插入
        outputNames[firstUnused] = $"{prefix}{m.Groups[2].Value}-{hops - 1}";
        outputUsed[firstUnused] = false;
        return BuildLine(source, parts[0], outputNames, outputUsed, info);
    }

    private static string BuildLine(string source, string dest, string[] names, bool[] used, string info)
    {
        var sb = new StringBuilder(source.Length + dest.Length + info.Length + names.Length * 9 + 4);
        sb.Append(source).Append('>').Append(dest);
        for (var i = 0; i < names.Length; i++)
        {
            sb.Append(',').Append(names[i]);
            if (used[i]) sb.Append('*');
        }
        sb.Append(':').Append(info);
        return sb.ToString();
    }
}
