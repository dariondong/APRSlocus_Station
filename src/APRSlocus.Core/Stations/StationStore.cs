using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Stations;

/// <summary>台站更新事件。</summary>
public sealed class StationUpdateEventArgs : EventArgs
{
    public required Station Station { get; init; }
    public required AprsPacket Packet { get; init; }
    public bool IsNew { get; init; }
}

/// <summary>
/// 高性能台站数据库：ConcurrentDictionary + 单台站锁。
/// APRS-IS 满速（数千包/分钟）下仍保持低延迟；查询接口返回引用快照。
/// </summary>
public sealed class StationStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Station> _stations =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly object _pruneLock = new();

    public event EventHandler<StationUpdateEventArgs>? StationUpdated;
    public event EventHandler<AprsPacket>? PacketIngested;

    public int Count => _stations.Count;
    public int MaxStations { get; set; } = 100_000;
    public int RetentionDays { get; set; } = 7;
    public double TrackMinDistanceMeters { get; set; } = 25;
    public int TrackMinIntervalSeconds { get; set; } = 20;

    public Station? Get(string call) =>
        _stations.TryGetValue(call, out var s) ? s : null;

    public IReadOnlyCollection<Station> Snapshot() => _stations.Values.ToArray();

    /// <summary>处理一条解析后的报文并更新台站。</summary>
    public Station? Apply(AprsPacket packet)
    {
        PacketIngested?.Invoke(this, packet);

        var targetCall = packet.ObjectName is { Length: > 0 } obj ? obj : packet.Source;
        if (string.IsNullOrWhiteSpace(targetCall)) return null;

        Station? station = null;
        var isNew = false;

        if (packet.Position is not null)
        {
            station = _stations.GetOrAdd(targetCall, _ =>
            {
                isNew = true;
                return new Station(targetCall, packet.Position.Latitude, packet.Position.Longitude)
                {
                    FirstHeard = packet.ReceivedAt
                };
            });
            isNew = isNew || station.PacketCount == 0;

            lock (station.Sync)
            {
                var p = packet.Position;
                station.Latitude = p.Latitude;
                station.Longitude = p.Longitude;
                station.Symbol = string.IsNullOrEmpty(p.Symbol) ? ">" : p.Symbol;
                station.SymbolTable = string.IsNullOrEmpty(p.SymbolTable) ? "/" : p.SymbolTable;
                if (!string.IsNullOrEmpty(p.Comment)) station.Comment = p.Comment;
                if (p.AltitudeMeters is not null) station.AltitudeMeters = p.AltitudeMeters;
                if (p.SpeedKmh is not null) station.SpeedKmh = p.SpeedKmh;
                if (p.CourseDegrees is not null) station.CourseDegrees = p.CourseDegrees;
                if (p.FixTime is not null) station.PositionTime = p.FixTime;
                station.LastHeard = packet.ReceivedAt;
                if (!string.IsNullOrEmpty(packet.Path)) station.Path = packet.Path;
                if (!string.IsNullOrEmpty(packet.ToCall)) station.ToCall = packet.ToCall;
                station.HeardVia = packet.Channel;
                station.LastRaw = packet.RawLine;
                station.PacketCount++;
                if (packet.ObjectName is { Length: > 0 })
                {
                    station.IsObject = true;
                    station.ObjectOwner = packet.Source;
                    if (packet.ObjectAlive == false) station.LastHeard = DateTime.UtcNow.AddDays(-2);
                }
                if (packet.Weather is not null) station.Weather = packet.Weather;
                if (packet.Telemetry is not null) station.Telemetry = packet.Telemetry;
                AppendTrack(station, p);
            }

            // 限制台站总数：优先淘汰最久未听到的非收藏台站
            if (isNew && _stations.Count > MaxStations) TrimOldest();
            StationUpdated?.Invoke(this, new StationUpdateEventArgs
            {
                Station = station,
                Packet = packet,
                IsNew = isNew
            });
            return station;
        }

        // 无位置报文：只更新已有台站，避免把 (0,0) 画到地图上
        if (!_stations.TryGetValue(targetCall, out station))
        {
            // 对象若声明失效，仍然要更新已有对象
            return null;
        }

        lock (station.Sync)
        {
            station.LastHeard = packet.ReceivedAt;
            station.LastRaw = packet.RawLine;
            station.HeardVia = packet.Channel;
            station.PacketCount++;
            if (!string.IsNullOrEmpty(packet.Path)) station.Path = packet.Path;
            if (!string.IsNullOrEmpty(packet.ToCall)) station.ToCall = packet.ToCall;
            if (packet.Weather is not null) station.Weather = packet.Weather;
            if (packet.Telemetry is not null) station.Telemetry = packet.Telemetry;
            if (!string.IsNullOrEmpty(packet.StatusText)) station.StatusText = packet.StatusText;
            if (packet.ObjectAlive == false && !string.IsNullOrEmpty(packet.ObjectName))
                station.LastHeard = DateTime.UtcNow.AddDays(-2);
        }

        StationUpdated?.Invoke(this, new StationUpdateEventArgs
        {
            Station = station,
            Packet = packet,
            IsNew = false
        });
        return station;
    }

    private void AppendTrack(Station station, AprsPosition p)
    {
        var now = DateTime.UtcNow;
        if (station.Track.Count > 0)
        {
            var last = station.Track[^1];
            var dist = Geo.GeoMath.DistanceKm(last.Latitude, last.Longitude, p.Latitude, p.Longitude) * 1000;
            if (dist < TrackMinDistanceMeters &&
                (now - last.Time).TotalSeconds < TrackMinIntervalSeconds)
                return;
        }

        station.Track.Add(new TrackPoint(p.Latitude, p.Longitude, now, p.SpeedKmh, p.AltitudeMeters));
        if (station.Track.Count > station.MaxTrackPoints)
            station.Track.RemoveRange(0, station.Track.Count - station.MaxTrackPoints);
    }

    /// <summary>清理超过保留天数的台站，返回删除数量。</summary>
    public int Prune(DateTime? now = null)
    {
        var cutoff = (now ?? DateTime.UtcNow).AddDays(-RetentionDays);
        var removed = 0;
        foreach (var kv in _stations)
        {
            if (kv.Value.Favorite) continue;
            if (kv.Value.LastHeard < cutoff)
            {
                if (_stations.TryRemove(kv.Key, out _)) removed++;
            }
        }
        return removed;
    }

    public int ClearOffline(TimeSpan age)
    {
        var cutoff = DateTime.UtcNow - age;
        var removed = 0;
        foreach (var kv in _stations)
        {
            if (kv.Value.Favorite) continue;
            if (kv.Value.LastHeard < cutoff && _stations.TryRemove(kv.Key, out _)) removed++;
        }
        return removed;
    }

    public void Clear()
    {
        _stations.Clear();
    }

    private void TrimOldest()
    {
        lock (_pruneLock)
        {
            var target = Math.Max(1, MaxStations - MaxStations / 20);
            if (_stations.Count <= target) return;
            foreach (var kv in _stations.OrderBy(k => k.Value.Favorite ? 1 : 0)
                         .ThenBy(k => k.Value.LastHeard)
                         .Take(_stations.Count - target))
            {
                _stations.TryRemove(kv.Key, out _);
            }
        }
    }

    public IReadOnlyList<Station> Query(
        string? search = null,
        StationStatus? status = null,
        StationTypeGroup? type = null,
        bool? favorite = null,
        bool? aprsLocus = null,
        double? nearLat = null, double? nearLon = null, double? radiusKm = null)
    {
        IEnumerable<Station> q = _stations.Values;
        if (status is not null) q = q.Where(s => s.EffectiveStatus == status);
        if (type is not null) q = q.Where(s => s.TypeGroup == type);
        if (favorite == true) q = q.Where(s => s.Favorite);
        if (aprsLocus == true) q = q.Where(s => s.IsAprsLocusStation);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(s =>
                s.Call.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Comment?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.Alias?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.Grid?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (nearLat is not null && nearLon is not null && radiusKm is not null)
        {
            var lat = nearLat.Value;
            var lon = nearLon.Value;
            var r = radiusKm.Value;
            q = q.Where(s => s.DistanceKmTo(lat, lon) <= r);
        }

        return q.ToArray();
    }
}
