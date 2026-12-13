using APRSlocus.Core.Aprs;
using APRSlocus.Core.Beacon;
using APRSlocus.Core.Messaging;
using APRSlocus.Core.Network;
using APRSlocus.Core.Services;
using APRSlocus.Core.Settings;
using APRSlocus.Core.Stations;
using APRSlocus.Core.Storage;

namespace APRSlocusStation.Services;

/// <summary>应用组合根：设置、数据库、链路、声卡、信标、GPS 与统计。</summary>
public sealed class AppServices : IDisposable
{
    private readonly object _sync = new();
    private readonly Queue<long> _packetTicks = new();
    private readonly HashSet<string> _favorites = new(StringComparer.OrdinalIgnoreCase);
    private System.Threading.Timer? _beaconTimer;
    private bool _disposed;
    private double? _myLat;
    private double? _myLon;
    private double? _myAlt;

    public SettingsStore SettingsStore { get; private set; } = null!;
    public AppSettings Settings { get; private set; } = new();
    public AprsDatabase Database { get; private set; } = null!;
    public StationStore Stations { get; private set; } = null!;
    public PacketLog Packets { get; private set; } = null!;
    public MessageService Messages { get; private set; } = null!;
    public AprsChannelManager Channels { get; private set; } = null!;
    public AudioTncService Audio { get; private set; } = null!;
    public BeaconService Beacon { get; private set; } = null!;
    public LogService Logs { get; private set; } = null!;
    public GpsService Gps { get; private set; } = null!;
    public DigipeaterService Digipeater { get; private set; } = null!;
    public AprsTtService AprsTt { get; private set; } = null!;

    public double? MyLatitude => _myLat;
    public double? MyLongitude => _myLon;
    public double? MyAltitude => _myAlt;
    public bool HasMyPosition => _myLat is not null && _myLon is not null;

    public event EventHandler? SettingsApplied;
    public event EventHandler? MyPositionChanged;
    public event EventHandler<ChatMessage>? MessageAdded;
    public event EventHandler<ChatMessage>? MessageUpdated;
    public event EventHandler<string>? BeaconSent;
    public event EventHandler? StatisticsChanged;

    public int PacketsPerMinute
    {
        get
        {
            lock (_sync)
            {
                PrunePacketTicks();
                return _packetTicks.Count;
            }
        }
    }

    public double PacketsPerSecond
    {
        get
        {
            lock (_sync)
            {
                PrunePacketTicks();
                var cutoff = DateTime.UtcNow.AddSeconds(-5).Ticks;
                return _packetTicks.Count(t => t >= cutoff) / 5.0;
            }
        }
    }

    public void Initialize()
    {
        SettingsStore = new SettingsStore();
        Settings = SettingsStore.Load();
        Database = new AprsDatabase(SettingsStore.DataFile);
        Logs = new LogService();
        Stations = new StationStore();
        Packets = new PacketLog();
        Messages = new MessageService();
        Channels = new AprsChannelManager(Stations, Packets, Messages);
        Audio = new AudioTncService();
        Beacon = new BeaconService();
        Gps = new GpsService();
        Digipeater = new DigipeaterService();
        AprsTt = new AprsTtService();
        Channels.Digipeater = Digipeater;
        Digipeater.SendAsync = (line, channel) => Channels.SendTnc2Async(line, channel);
        AprsTt.SendAsync = (line, channel) => Channels.SendTnc2Async(line, channel);
        Channels.AudioTx = (line, ct) => Audio.SendTnc2Async(line, ct);

        ApplyRuntimeSettings(Settings);

        foreach (var fav in Database.LoadFavorites())
        {
            _favorites.Add(fav);
            var station = Stations.Get(fav);
            if (station is not null) station.Favorite = true;
        }

        Messages.LoadHistory(Database.LoadMessages());

        WireEvents();

        _myLat = Settings.MyLatitude;
        _myLon = Settings.MyLongitude;
        _myAlt = Settings.MyAltitudeMeters;

        _beaconTimer = new System.Threading.Timer(_ => BeaconTick(), null,
            TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1));

        if (Settings.GpsEnabled && !string.IsNullOrWhiteSpace(Settings.GpsSerialPort))
            Gps.Start(Settings.GpsSerialPort, Settings.GpsBaudRate);

        if (Settings.AudioEnabled) Audio.Start(Settings);
        Channels.AudioConnected = Audio.IsRunning;
        Channels.AudioTx = (line, ct) => Audio.SendTnc2Async(line, ct);

        Logs.Info("系统", "APRSlocus Station 已启动");

        if (Environment.GetEnvironmentVariable("APRSLOCUS_DEMO") == "1")
            SeedDemoStations();
    }

    /// <summary>演示数据（仅 APRSLOCUS_DEMO=1 时启用，用于离线展示界面）。</summary>
    private void SeedDemoStations()
    {
        var samples = new[]
        {
            "BG7LZQ-9>APALOC,WIDE1-1:!2232.58N/11403.42E>091/035/A=000045APRSlocus Station demo",
            "VR2ABC-7>APRS,WIDE1-1:!2220.10N/11410.20E>180/012/A=000120移动测试台",
            "VR2XYZ-1>APRS,WIDE2-1:!2225.45N/11405.70E#Hong Kong iGate 144.640MHz",
            "BA7ABC>APRS:>APRSlocus Station 固定台",
            "BD7XYZ-5>APRS,WIDE1-1:!2236.20N/11358.10E_220/006g005t077h55b10132深圳湾气象",
            "BG7TEST-3>APRS:!2239.30N/11407.80E-APRS 中继 439.600",
            "VR2WX-2>APRS:!2222.70N/11412.60E_090/002g001t082h70b10110天气站",
            "BG7MOBILE>APALOC:!2234.12N/11401.55E>270/060/A=000080通勤中",
            "BA7FIXED>APRS:!2230.00N/11356.00E!固定台 QTH",
            "VR2IS-10>APRS:!2228.80N/11408.50E#iGate 144.640",
            "BG7NEW-1>APRS:!2242.30N/11402.20E>045/025/A=000150",
            "VR2SEA-8>APRS:!2218.40N/11415.30E=航标/海上移动",
            "BG7EMERG>APRS:!2231.10N/11409.00E!EMERGENCY TEST",
            "VR2FMO-4>APRS:!2226.20N/11359.40E>APFMO 深圳 FMO",
            "BG7TINY-2>APRS:!2237.30N/11411.70E>180/018/A=000030",
            "VR2HIKER>APRS:!2246.50N/11416.20E[徒步中 大帽山",
            "BG7WX-6>APRS:!2224.40N/11400.10E_270/008g012t070h88b10090",
            "VR2DIGI-3>APRS:!2227.10N/11406.20E#数字中继 438.650/144.640MHz"
        };
        foreach (var line in samples)
        {
            var p = APRSlocus.Core.Aprs.AprsParser.ParseTnc2(line, AprsChannel.Internal,
                DateTime.UtcNow.AddSeconds(-Random.Shared.Next(1, 60)));
            if (p is not null)
            {
                Stations.Apply(p);
                Packets.Add(p);
            }
        }
    }

    private void WireEvents()
    {
        Channels.PacketParsed += (_, packet) =>
        {
            lock (_sync)
            {
                _packetTicks.Enqueue(DateTime.UtcNow.Ticks);
                PrunePacketTicks();
            }
            StatisticsChanged?.Invoke(this, EventArgs.Empty);
        };

        Channels.Log += (_, msg) => Logs.Info("链路", msg);
        Channels.ChannelStatusChanged += (_, e) =>
        {
            var level = e.State switch
            {
                LinkState.Connected => LogLevel.Info,
                LinkState.Unverified => LogLevel.Warn,
                LinkState.Error => LogLevel.Error,
                _ => LogLevel.Debug
            };
            Logs.Add(level, e.Channel.ToString(), e.Message);
        };

        Stations.StationUpdated += (_, e) =>
        {
            if (e.IsNew && _favorites.Contains(e.Station.Call)) e.Station.Favorite = true;
        };

        Messages.MessageAdded += (_, m) =>
        {
            Database.AddMessage(m);
            MessageAdded?.Invoke(this, m);
        };
        Messages.MessageUpdated += (_, m) =>
        {
            Database.UpdateMessage(m);
            MessageUpdated?.Invoke(this, m);
        };

        Audio.LineReceived += (_, line) => Channels.IngestLine(line, AprsChannel.Audio);
        Audio.Log += (_, msg) => Logs.Info("声卡", msg);
        Audio.LevelUpdated += (_, e) => StatisticsChanged?.Invoke(this, EventArgs.Empty);
        Audio.SpectrumUpdated += (_, e) => SpectrumUpdated?.Invoke(this, e);
        Audio.DtmfDigit += d => AprsTt.ProcessDigit(d);

        Digipeater.Log += (_, msg) => Logs.Info("中继", msg);
        AprsTt.Log += (_, msg) => Logs.Info("APRStt", msg);

        Gps.Log += (_, msg) => Logs.Info("GPS", msg);
        Gps.FixReceived += (_, fix) =>
        {
            _myLat = fix.Latitude;
            _myLon = fix.Longitude;
            if (fix.AltitudeMeters is not null) _myAlt = fix.AltitudeMeters;
            Settings.MyLatitude = fix.Latitude;
            Settings.MyLongitude = fix.Longitude;
            if (fix.AltitudeMeters is not null) Settings.MyAltitudeMeters = fix.AltitudeMeters;
            if (Settings.AprsTtOriginLat is null) AprsTt.OriginLatitude = fix.Latitude;
            if (Settings.AprsTtOriginLon is null) AprsTt.OriginLongitude = fix.Longitude;
            MyPositionChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler<SpectrumEventArgs>? SpectrumUpdated;

    public void ApplyRuntimeSettings(AppSettings settings)
    {
        Settings = settings;
        Station.OnlineWindowSeconds = Math.Clamp(settings.OnlineWindowMinutes, 1, 240) * 60;
        Stations.RetentionDays = Math.Clamp(settings.RetentionDays, 1, 3650);
        Stations.MaxStations = Math.Clamp(settings.MaxStations, 50, 500_000);
        Packets.Capacity = Math.Clamp(settings.PacketLogCapacity, 1000, 500_000);
        Messages.AutoAck = settings.AutoAck;
        Messages.AcceptOtherSsid = settings.AcceptOtherSsidMessages;
        Messages.DestinationHeader = settings.Destination;
        Messages.MyCall = settings.FullCallsign;
        settings.ApplyBeacon(Beacon.Settings);

        Digipeater.Enabled = settings.DigipeaterEnabled;
        Digipeater.MyCall = settings.FullCallsign;
        Digipeater.Alias = settings.DigipeaterAlias;
        Digipeater.MaxHops = Math.Clamp(settings.DigipeaterMaxHops, 1, 7);
        Digipeater.DelayMs = Math.Clamp(settings.DigipeaterDelayMs, 0, 5000);
        Digipeater.DupeSeconds = Math.Clamp(settings.DigipeaterDupeSeconds, 1, 600);
        Digipeater.RatePerMinute = Math.Clamp(settings.DigipeaterRatePerMinute, 1, 600);

        AprsTt.Enabled = settings.AprsTtEnabled;
        AprsTt.MyCall = settings.FullCallsign;
        AprsTt.OriginLatitude = settings.AprsTtOriginLat ?? settings.MyLatitude;
        AprsTt.OriginLongitude = settings.AprsTtOriginLon ?? settings.MyLongitude;
        AprsTt.GridKm = settings.AprsTtGridKm <= 0 ? 1.609344 : settings.AprsTtGridKm;
    }

    public async Task ApplyAsync(AppSettings settings, bool restartLinks = true, bool restartAudio = true)
    {
        ApplyRuntimeSettings(settings);
        SettingsStore.Save(settings);

        if (!string.IsNullOrWhiteSpace(settings.FullCallsign))
        {
            // 自动按本机位置生成服务端过滤器
            if (settings.AutoFilterFromPosition && settings.MyLatitude is not null &&
                settings.MyLongitude is not null && string.IsNullOrWhiteSpace(settings.AprsIsFilter))
            {
                settings.AprsIsFilter = AprsFilterBuilder.Build(
                    settings.MyLatitude, settings.MyLongitude, settings.FilterRadiusKm, null);
            }

            await Channels.ApplySettingsAsync(settings, restartLinks).ConfigureAwait(false);
            if (restartLinks && settings.AprsIsAutoConnect && !string.IsNullOrWhiteSpace(settings.AprsIsHost))
                await Channels.StartLinksAsync().ConfigureAwait(false);
        }

        if (restartAudio)
        {
            Audio.Stop();
            if (settings.AudioEnabled) Audio.Start(settings);
            Channels.AudioConnected = Audio.IsRunning;
            Channels.AudioTx = (line, ct) => Audio.SendTnc2Async(line, ct);
        }

        Gps.Stop();
        if (settings.GpsEnabled && !string.IsNullOrWhiteSpace(settings.GpsSerialPort))
            Gps.Start(settings.GpsSerialPort, settings.GpsBaudRate);

        _myLat = settings.MyLatitude ?? _myLat;
        _myLon = settings.MyLongitude ?? _myLon;
        _myAlt = settings.MyAltitudeMeters ?? _myAlt;

        SettingsApplied?.Invoke(this, EventArgs.Empty);
        Logs.Info("设置", "配置已应用");
    }

    public async Task ConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(Settings.FullCallsign))
        {
            Logs.Warn("连接", "尚未设置呼号");
            return;
        }
        await ApplyAsync(Settings, restartLinks: true, restartAudio: false).ConfigureAwait(false);
        await Channels.StartLinksAsync().ConfigureAwait(false);
    }

    public async Task DisconnectAsync()
    {
        await Channels.StopLinksAsync().ConfigureAwait(false);
        Logs.Info("连接", "所有链路已断开");
    }

    public void SetMyPosition(double lat, double lon, double? alt = null)
    {
        _myLat = lat;
        _myLon = lon;
        if (alt is not null) _myAlt = alt;
        Settings.MyLatitude = lat;
        Settings.MyLongitude = lon;
        if (alt is not null) Settings.MyAltitudeMeters = alt;
        if (Settings.AprsTtOriginLat is null) AprsTt.OriginLatitude = lat;
        if (Settings.AprsTtOriginLon is null) AprsTt.OriginLongitude = lon;
        SettingsStore.Save(Settings);
        MyPositionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleFavorite(Station station)
    {
        station.Favorite = !station.Favorite;
        if (station.Favorite) _favorites.Add(station.Call);
        else _favorites.Remove(station.Call);
        Database.SetFavorite(station.Call, station.Favorite);
    }

    public bool IsFavorite(string call) => _favorites.Contains(call);

    public async Task<bool> SendBeaconNowAsync()
    {
        if (!HasMyPosition)
        {
            Logs.Warn("信标", "尚未设置本机位置");
            return false;
        }
        Beacon.ForceNext();
        return await SendBeaconInternalAsync(DateTime.UtcNow).ConfigureAwait(false);
    }

    private async Task<bool> SendBeaconInternalAsync(DateTime now)
    {
        if (!HasMyPosition) return false;
        if (!Beacon.TryBuildBeacon(_myLat!.Value, _myLon!.Value, null, null, _myAlt, now, out var line) ||
            line is null) return false;

        var channel = Channels.ResolveTxChannel(AprsChannel.Internal);
        var ok = await Channels.SendTnc2Async(line, channel).ConfigureAwait(false);
        if (ok)
        {
            BeaconSent?.Invoke(this, line);
            Logs.Info("信标", "已发送: " + line);
        }
        return ok;
    }

    private void BeaconTick()
    {
        if (_disposed) return;
        try
        {
            if (!Settings.BeaconEnabled || !HasMyPosition) return;
            _ = SendBeaconInternalAsync(DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            Logs.Error("信标", ex.Message);
        }
    }

    private void PrunePacketTicks()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-1).Ticks;
        while (_packetTicks.Count > 0 && _packetTicks.Peek() < cutoff) _packetTicks.Dequeue();
        // 防止极端流量把队列撑大
        while (_packetTicks.Count > 200_000) _packetTicks.Dequeue();
    }

    public void SaveSettings() => SettingsStore.Save(Settings);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _beaconTimer?.Dispose(); } catch { }
        try { Audio.Dispose(); } catch { }
        try { Gps.Dispose(); } catch { }
        try { Channels.DisposeAsync().AsTask().Wait(1500); } catch { }
        try { Messages.Dispose(); } catch { }
        try { Database.Dispose(); } catch { }
    }
}
