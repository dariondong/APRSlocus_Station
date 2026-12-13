using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Stations;

public sealed class PacketRecord
{
    public required long Sequence { get; init; }
    public required AprsPacket Packet { get; init; }
    public string Summary { get; init; } = "";
    public DateTime ReceivedAt => Packet.ReceivedAt;
}

/// <summary>环形报文日志（有界、线程安全、低分配）。</summary>
public sealed class PacketLog
{
    private readonly Queue<PacketRecord> _records = new();
    private readonly object _sync = new();
    private long _sequence;

    public int Capacity { get; set; } = 50_000;
    public event EventHandler<PacketRecord>? Added;

    public PacketRecord Add(AprsPacket packet)
    {
        var record = new PacketRecord
        {
            Sequence = Interlocked.Increment(ref _sequence),
            Packet = packet,
            Summary = Summarize(packet)
        };

        lock (_sync)
        {
            _records.Enqueue(record);
            while (_records.Count > Capacity) _records.Dequeue();
        }
        Added?.Invoke(this, record);
        return record;
    }

    public IReadOnlyList<PacketRecord> Snapshot(int limit = 2000)
    {
        lock (_sync)
        {
            if (_records.Count <= limit) return _records.Reverse().ToArray();
            return _records.Skip(_records.Count - limit).Reverse().ToArray();
        }
    }

    public IReadOnlyList<PacketRecord> Query(string? search, AprsPacketKind? kind, int limit = 5000)
    {
        lock (_sync)
        {
            IEnumerable<PacketRecord> q = _records.Reverse();
            if (kind is not null) q = q.Where(r => r.Packet.Kind == kind);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(r =>
                    r.Packet.RawLine.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                    r.Packet.Source.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                    r.Summary.Contains(t, StringComparison.OrdinalIgnoreCase));
            }
            return q.Take(limit).ToArray();
        }
    }

    public void Clear()
    {
        lock (_sync) _records.Clear();
    }

    public int Count
    {
        get { lock (_sync) return _records.Count; }
    }

    public static string Summarize(AprsPacket p)
    {
        if (p.Message is not null)
        {
            return p.Message.Kind switch
            {
                AprsMessageKind.Ack => $"ack {p.Message.AckId}",
                AprsMessageKind.Reject => $"rej {p.Message.AckId}",
                _ => $"→ {p.Message.Addressee}: {p.Message.Text}"
            };
        }
        if (p.Position is not null)
        {
            var pos = $"{p.Position.Latitude:F4}, {p.Position.Longitude:F4}";
            if (p.Position.SpeedKmh is not null) pos += $" · {p.Position.SpeedKmh:F0} km/h";
            if (p.Position.AltitudeMeters is not null) pos += $" · {p.Position.AltitudeMeters:F0} m";
            return pos;
        }
        if (p.Weather is not null)
        {
            var w = p.Weather;
            var parts = new List<string>(4);
            if (w.TemperatureC is not null) parts.Add($"{w.TemperatureC:F1}°C");
            if (w.WindSpeedKmh is not null) parts.Add($"{w.WindDirection:F0}° {w.WindSpeedKmh:F0}km/h");
            if (w.HumidityPercent is not null) parts.Add($"{w.HumidityPercent:F0}%");
            if (w.PressureHpa is not null) parts.Add($"{w.PressureHpa:F1}hPa");
            return parts.Count == 0 ? "气象" : string.Join(" · ", parts);
        }
        if (p.StatusText is not null) return p.StatusText;
        if (p.Telemetry is not null) return $"T#{p.Telemetry.Sequence}";
        if (p.ObjectName is not null) return p.ObjectName;
        return p.Info.Length > 80 ? p.Info[..80] : p.Info;
    }
}
