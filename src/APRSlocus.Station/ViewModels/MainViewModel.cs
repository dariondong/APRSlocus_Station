using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Messaging;
using APRSlocus.Core.Network;
using APRSlocus.Core.Radios;
using APRSlocus.Core.Services;
using APRSlocus.Core.Settings;
using APRSlocus.Core.Stations;
using APRSlocusStation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace APRSlocusStation.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _slowTimer;
    private readonly DispatcherTimer _mapTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly ConcurrentQueue<Station> _stationQueue = new();
    private readonly ConcurrentQueue<PacketRecord> _packetQueue = new();
    private readonly ConcurrentQueue<ChatMessage> _messageQueue = new();
    private readonly ConcurrentQueue<ChatMessage> _messageUpdateQueue = new();
    private readonly ConcurrentQueue<LogEntry> _logQueue = new();
    private readonly Dictionary<string, StationRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ChatThreadRow> _threads = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ChatMessageRow> _chatRows = new();
    private int _tick;
    private int _pruneTicks;
    private DateTime _startedAt = DateTime.UtcNow;
    private DateTime _lastBeacon = DateTime.MinValue;
    private string _appliedTheme = "dark";
    private string _appliedLanguage = "zh-CN";

    public MainViewModel(AppServices services)
    {
        _services = services;
        Settings = services.Settings;
        _dispatcher = Dispatcher.CurrentDispatcher;

        StationRows = new ObservableCollection<StationRow>();
        StationsView = CollectionViewSource.GetDefaultView(StationRows);
        StationsView.Filter = FilterStation;

        Threads = new ObservableCollection<ChatThreadRow>();
        ThreadsView = CollectionViewSource.GetDefaultView(Threads);
        ThreadsView.Filter = FilterThread;

        ChatMessages = new ObservableCollection<ChatMessageRow>();
        PacketRows = new ObservableCollection<PacketRow>();
        PacketsView = CollectionViewSource.GetDefaultView(PacketRows);
        PacketsView.Filter = FilterPacket;
        Logs = new ObservableCollection<LogRow>();

        AudioInputDevices = new ObservableCollection<string>();
        AudioOutputDevices = new ObservableCollection<string>();
        SerialPorts = new ObservableCollection<string>();

        ConnectCommand = new AsyncRelayCommand(ConnectToggleAsync);
        DisconnectCommand = new AsyncRelayCommand(() => _services.DisconnectAsync());
        BeaconNowCommand = new AsyncRelayCommand(BeaconNowAsync);
        SendMessageCommand = new AsyncRelayCommand(SendMessageAsync);
        StartChatCommand = new RelayCommand(StartChat);
        ClearPacketsCommand = new RelayCommand(ClearPackets);
        ClearLogsCommand = new RelayCommand(() => { Logs.Clear(); _services.Logs.Clear(); });
        SaveSettingsCommand = new AsyncRelayCommand(SaveSettingsAsync);
        ApplyHamlibCommand = new AsyncRelayCommand(ApplyHamlibAsync);
        TestHamlibPttCommand = new AsyncRelayCommand(TestHamlibPttAsync);
        ToggleFavoriteCommand = new RelayCommand(ToggleFavorite);
        CenterSelectedCommand = new RelayCommand(CenterSelected);
        SetMyPositionCommand = new RelayCommand(SetMyPositionFromInputs);
        UseSelectedAsMyPositionCommand = new RelayCommand(UseSelectedAsMyPosition);
        CopyPositionCommand = new RelayCommand(CopyPosition);
        OpenAprsFiCommand = new RelayCommand(OpenAprsFi);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        OpenWebsiteCommand = new RelayCommand(() => OpenUrl("https://aprslocus.theez.top"));
        OpenGitHubCommand = new RelayCommand(() => OpenUrl("https://github.com/dariondong/APRSLocus"));
        CheckUpdateCommand = new RelayCommand(() => OpenUrl("https://github.com/dariondong/APRSLocus/releases"));
        CopyAboutCommand = new RelayCommand(CopyAbout);
        ResetOobeCommand = new RelayCommand(ResetOobe);
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        ToggleAudioCommand = new AsyncRelayCommand(ToggleAudioAsync);
        SendTestFrameCommand = new AsyncRelayCommand(SendTestFrameAsync);
        SelectStationCommand = new RelayCommand<StationRow>(SelectStationRow);
        ClearFilterCommand = new RelayCommand(ClearFilters);
        RefreshViewCommand = new RelayCommand(() => StationsView.Refresh());

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _uiTimer.Tick += (_, _) => UiTick();
        _slowTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _slowTimer.Tick += (_, _) => SlowTick();
        _mapTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(800) };
        _mapTimer.Tick += (_, _) => MapInvalidated?.Invoke();
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();

        ReferenceLatitude = _services.MyLatitude;
        ReferenceLongitude = _services.MyLongitude;
        StationRow.ReferenceLatitude = ReferenceLatitude;
        StationRow.ReferenceLongitude = ReferenceLongitude;

        RefreshDevices();
        LoadThreads();
        UpdateConnectionState();
        UpdatePositionText();
        UpdateClock();
    }

    // ───────────── 服务与集合 ─────────────
    public AppServices Services => _services;
    public AppSettings Settings { get; private set; } = null!;
    public StationStore StationStore => _services.Stations;
    public PacketLog PacketLog => _services.Packets;
    public MessageService Messages => _services.Messages;
    public AudioTncService Audio => _services.Audio;
    public LogService LogsService => _services.Logs;

    public ObservableCollection<StationRow> StationRows { get; }
    public ICollectionView StationsView { get; }
    public ObservableCollection<ChatThreadRow> Threads { get; }
    public ICollectionView ThreadsView { get; }
    public ObservableCollection<ChatMessageRow> ChatMessages { get; }
    public ObservableCollection<PacketRow> PacketRows { get; }
    public ICollectionView PacketsView { get; }
    public ObservableCollection<LogRow> Logs { get; }

    // ───────────── 事件 ─────────────
    public event Action<string>? NavigationRequested;
    public event Action<double, double, int>? CenterMapRequested;
    public event Action? MapInvalidated;
    public event Action? SelectedStationChanged;
    public event Action? MyPositionChanged;
    public event Action<SpectrumEventArgs>? SpectrumArrived;
    public event Action? ChatChanged;
    public event Action? ConnectionChanged;

    // ───────────── 状态属性 ─────────────
    private StationRow? _selectedStation;
    public StationRow? SelectedStation
    {
        get => _selectedStation;
        set
        {
            if (!SetProperty(ref _selectedStation, value)) return;
            SelectedStationChanged?.Invoke();
            OnPropertyChanged(nameof(HasSelectedStation));
            OnPropertyChanged(nameof(SelectedStationWeather));
            OnPropertyChanged(nameof(SelectedStationTelemetry));
            if (value is not null && FollowMode)
                CenterMapRequested?.Invoke(value.Latitude, value.Longitude, 11);
        }
    }
    public bool HasSelectedStation => SelectedStation is not null;
    public string SelectedStationWeather => SelectedStation?.WeatherText ?? "";
    public string SelectedStationTelemetry => SelectedStation?.Station.Telemetry is null
        ? "" : FormatTelemetry(SelectedStation.Station.Telemetry);

    private ChatThreadRow? _selectedThread;
    public ChatThreadRow? SelectedThread
    {
        get => _selectedThread;
        set
        {
            if (!SetProperty(ref _selectedThread, value)) return;
            if (value is not null)
            {
                value.Unread = 0;
                LoadChatMessages(value.Peer);
            }
            OnPropertyChanged(nameof(HasSelectedThread));
            OnPropertyChanged(nameof(SelectedPeer));
        }
    }
    public bool HasSelectedThread => SelectedThread is not null;
    public string SelectedPeer => SelectedThread?.Peer ?? "";

    private PacketRow? _selectedPacket;
    public PacketRow? SelectedPacket
    {
        get => _selectedPacket;
        set
        {
            if (SetProperty(ref _selectedPacket, value))
                OnPropertyChanged(nameof(HasSelectedPacket));
        }
    }
    public bool HasSelectedPacket => SelectedPacket is not null;

    // ───────────── 搜索 / 筛选 ─────────────
    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) { StationsView.Refresh(); OnPropertyChanged(nameof(HasActiveFilters)); } }
    }

    public bool ShowAll { get => _statusFilter == 0; set => SetStatusFilter(value, 0); }
    public bool ShowOnline { get => _statusFilter == 1; set => SetStatusFilter(value, 1); }
    public bool ShowMoving { get => _statusFilter == 2; set => SetStatusFilter(value, 2); }
    public bool ShowFavorites { get => _statusFilter == 3; set => SetStatusFilter(value, 3); }
    public bool ShowAprsLocus { get => _statusFilter == 4; set => SetStatusFilter(value, 4); }

    private int _statusFilter;
    private void SetStatusFilter(bool value, int which)
    {
        if (value) _statusFilter = which;
        else if (_statusFilter == which) _statusFilter = 0;

        OnPropertyChanged(nameof(ShowAll));
        OnPropertyChanged(nameof(ShowOnline));
        OnPropertyChanged(nameof(ShowMoving));
        OnPropertyChanged(nameof(ShowFavorites));
        OnPropertyChanged(nameof(ShowAprsLocus));
        OnPropertyChanged(nameof(HasActiveFilters));
        StationsView.Refresh();
    }

    private string _typeFilter = "全部";
    public string TypeFilter
    {
        get => _typeFilter;
        set { if (SetProperty(ref _typeFilter, value)) { StationsView.Refresh(); OnPropertyChanged(nameof(HasActiveFilters)); } }
    }
    public string[] TypeFilters { get; } = { "全部", "移动", "固定", "中继", "气象", "FMO", "其他" };

    private string _sortMode = "最近听到";
    public string SortMode
    {
        get => _sortMode;
        set { if (SetProperty(ref _sortMode, value)) ApplySort(); }
    }
    public string[] SortModes { get; } = { "最近听到", "呼号", "距离", "状态" };
    public bool HasActiveFilters => _statusFilter != 0 || OnlineOnly ||
        !string.IsNullOrWhiteSpace(SearchText) || (TypeFilter != "全部" && TypeFilter != Localization.Loc.T("全部"));

    private bool _onlineOnly;
    public bool OnlineOnly
    {
        get => _onlineOnly;
        set { if (SetProperty(ref _onlineOnly, value)) { StationsView.Refresh(); OnPropertyChanged(nameof(HasActiveFilters)); } }
    }

    private void ClearFilters()
    {
        _statusFilter = 0;
        ShowAll = true; ShowOnline = false; ShowMoving = false; ShowFavorites = false; ShowAprsLocus = false;
        SearchText = "";
        TypeFilter = "全部";
        OnlineOnly = false;
        StationsView.Refresh();
    }

    // ───────────── 统计 ─────────────
    private int _stationCount, _onlineCount, _movingCount, _visibleCount;
    public int StationCount { get => _stationCount; private set => SetProperty(ref _stationCount, value); }
    public int OnlineCount { get => _onlineCount; private set => SetProperty(ref _onlineCount, value); }
    public int MovingCount { get => _movingCount; private set => SetProperty(ref _movingCount, value); }
    public int VisibleCount { get => _visibleCount; private set => SetProperty(ref _visibleCount, value); }
    private int _packetsPerMinute, _packetLogCount;
    public int PacketsPerMinute { get => _packetsPerMinute; private set => SetProperty(ref _packetsPerMinute, value); }
    public double PacketsPerSecond { get; private set; }
    public int PacketLogCount { get => _packetLogCount; private set => SetProperty(ref _packetLogCount, value); }
    public string StationCountText => Localization.Loc.IsEnglish ? $"{StationCount:N0} stations" : $"{StationCount:N0} 台站";
    public string OnlineCountText => Localization.Loc.IsEnglish ? $"{OnlineCount:N0} online" : $"{OnlineCount:N0} 在线";
    public string MovingCountText => Localization.Loc.IsEnglish ? $"{MovingCount:N0} moving" : $"{MovingCount:N0} 移动";
    public string RateText => Localization.Loc.IsEnglish ? $"{PacketsPerMinute} pkt/min" : $"{PacketsPerMinute} 包/分";

    private string _clockText = "";
    public string ClockText { get => _clockText; private set => SetProperty(ref _clockText, value); }
    public string UtcClockText => DateTime.UtcNow.ToString("HH:mm:ss") + " UTC";

    // ───────────── 我的位置 ─────────────
    private double? _referenceLatitude, _referenceLongitude;
    public double? ReferenceLatitude
    {
        get => _referenceLatitude;
        private set => SetProperty(ref _referenceLatitude, value);
    }
    public double? ReferenceLongitude
    {
        get => _referenceLongitude;
        private set => SetProperty(ref _referenceLongitude, value);
    }
    private string _myPositionText = "未设置位置";
    public string MyPositionText { get => _myPositionText; private set => SetProperty(ref _myPositionText, value); }
    private string _myGrid = "--";
    public string MyGrid { get => _myGrid; private set => SetProperty(ref _myGrid, value); }
    public bool HasMyPosition => ReferenceLatitude is not null && ReferenceLongitude is not null;

    private string _inputLatitude = "";
    public string InputLatitude { get => _inputLatitude; set => SetProperty(ref _inputLatitude, value); }
    private string _inputLongitude = "";
    public string InputLongitude { get => _inputLongitude; set => SetProperty(ref _inputLongitude, value); }

    // ───────────── 连接状态 ─────────────
    private string _connectionSummary = "未连接";
    public string ConnectionSummary { get => _connectionSummary; private set => SetProperty(ref _connectionSummary, value); }
    private bool _anyConnected;
    public bool AnyConnected { get => _anyConnected; private set => SetProperty(ref _anyConnected, value); }
    private bool _aprsIsConnected;
    public bool AprsIsConnected { get => _aprsIsConnected; private set => SetProperty(ref _aprsIsConnected, value); }
    private bool _kissConnected;
    public bool KissConnected { get => _kissConnected; private set => SetProperty(ref _kissConnected, value); }
    private bool _audioConnected;
    public bool AudioConnected { get => _audioConnected; private set => SetProperty(ref _audioConnected, value); }
    private bool _gpsConnected;
    public bool GpsConnected { get => _gpsConnected; private set => SetProperty(ref _gpsConnected, value); }
    public string ConnectButtonText => AnyConnected ? Localization.Loc.T("断开") : Localization.Loc.T("连接");
    public string AprsIsSummary => _services.Settings.AprsIsHost.Length == 0
        ? "未配置服务器" : $"{_services.Settings.AprsIsHost}:{_services.Settings.AprsIsPort}";
    public string AprsIsStatusDetail { get; private set; } = "未连接";
    public string KissStatusDetail { get; private set; } = "未启用";
    public string AudioStatusDetail { get; private set; } = "未启用";
    public string GpsStatusDetail { get; private set; } = "未启用";

    private string _statusMessage = "";
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    private bool _statusMessageVisible;
    public bool StatusMessageVisible { get => _statusMessageVisible; private set => SetProperty(ref _statusMessageVisible, value); }

    // ───────────── 声卡实时指标 ─────────────
    private double _audioLevel, _audioPeak;
    private bool _audioSynced;
    private long _audioFrames;
    private int _audioBad;
    public double AudioLevel { get => _audioLevel; private set { if (SetProperty(ref _audioLevel, value)) OnPropertyChanged(nameof(AudioLevelText)); } }
    public double AudioPeak { get => _audioPeak; private set => SetProperty(ref _audioPeak, value); }
    public bool AudioSynced { get => _audioSynced; private set => SetProperty(ref _audioSynced, value); }
    public long AudioFrames { get => _audioFrames; private set { if (SetProperty(ref _audioFrames, value)) OnPropertyChanged(nameof(AudioFrameText)); } }
    public int AudioBadFrames { get => _audioBad; private set { if (SetProperty(ref _audioBad, value)) OnPropertyChanged(nameof(AudioBadText)); } }
    public string AudioLevelText => $"{(int)Math.Round(AudioLevel * 100)}%";
    public string AudioFrameText => AudioFrames.ToString("N0");
    public string AudioBadText => AudioBadFrames.ToString("N0");
    public string AudioPeakText => $"{(int)Math.Round(AudioPeak * 100)}%";
    public string AudioModeText => Settings.AudioMode == "HF300" ? "HF 300 bd" : "VHF 1200 bd";
    public string AudioDemodStatus => !_services.Audio.IsRunning ? Localization.Loc.T("未运行") : (AudioSynced ? Localization.Loc.T("已锁定") : Localization.Loc.T("监听中"));

    private string _dtmfDigits = "";
    public string DtmfDigits { get => _dtmfDigits; private set => SetProperty(ref _dtmfDigits, value); }
    public string AprsTtStatus => Settings.AprsTtEnabled ? "监听 DTMF" : "未启用";
    public string DigipeaterStatus => Settings.DigipeaterEnabled ? "运行中" : "未启用";

    // ───────────── 地图 ─────────────
    public string MapStyle
    {
        get => Settings.MapStyle;
        set
        {
            if (Settings.MapStyle == value) return;
            Settings.MapStyle = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MapDatum));
            MapSettingsChanged?.Invoke();
        }
    }
    public string[] MapStyles { get; } = { "dark", "osm", "light", "satellite", "gaode", "gaodeSat" };
    public string[] ThemeOptions { get; } = { "深色", "白色" };
    public string[] LanguageOptions { get; } = { "中文", "English" };
    public IReadOnlyList<SettingChoice> ThemeChoices => new[]
    {
        new SettingChoice("dark", Localization.Loc.T("深色")),
        new SettingChoice("light", Localization.Loc.T("白色"))
    };
    public IReadOnlyList<SettingChoice> LanguageChoices => new[]
    {
        new SettingChoice("zh-CN", "中文"),
        new SettingChoice("en-US", "English")
    };
    public IReadOnlyList<SettingChoice> MapEngineChoices => new[]
    {
        new SettingChoice("webview", "WebView2 (MapLibre)"),
        new SettingChoice("native", "Mapsui 原生地图")
    };
    public IReadOnlyList<SettingChoice> MapStyleChoices =>
        MapStyles.Select(style => new SettingChoice(style, style)).ToList();
    public string SelectedLanguage
    {
        get => Settings.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "English" : "中文";
        set => Settings.Language = value == "English" ? "en-US" : "zh-CN";
    }
    public string[] Fx25Modes { get; } = { "Off", "16", "32", "64" };
    public string SelectedFx25Mode
    {
        get => Settings.Fx25Mode;
        set => Settings.Fx25Mode = value;
    }
    public string SelectedTheme
    {
        get => Settings.Theme == "light" ? "白色" : "深色";
        set => Settings.Theme = value == "白色" ? "light" : "dark";
    }
    public string ThemeGlyph => Settings.Theme == "light" ? "\uE708" : "\uE706";

    public void ToggleTheme()
    {
        var next = Settings.Theme == "light" ? "dark" : "light";
        Settings.Theme = next;
        Settings.MapStyle = next == "light" ? "light" : "dark";
        _appliedTheme = next;
        _services.SaveSettings();
        if (Application.Current is App app) app.SwitchTheme(next);
    }
    public string MapDatum => MapStyle is "gaode" or "gaodeSat" or "dark" or "light" ? "gcj02" : "wgs84";
    public bool Clustering
    {
        get => Settings.MapClustering;
        set { if (Settings.MapClustering == value) return; Settings.MapClustering = value; OnPropertyChanged(); MapSettingsChanged?.Invoke(); }
    }
    public bool ShowLabels
    {
        get => Settings.MapShowLabels;
        set { if (Settings.MapShowLabels == value) return; Settings.MapShowLabels = value; OnPropertyChanged(); MapSettingsChanged?.Invoke(); }
    }
    public bool FollowMode { get; set; } = true;
    public event Action? MapSettingsChanged;
    public double? MapCenterLat => Settings.MapLatitude;
    public double? MapCenterLon => Settings.MapLongitude;
    public int MapZoom => Settings.MapZoom ?? 4;

    // ───────────── 消息 ─────────────
    private string _sendText = "";
    public string SendText
    {
        get => _sendText;
        set
        {
            if (!SetProperty(ref _sendText, value)) return;
            OnPropertyChanged(nameof(SendLengthText));
            OnPropertyChanged(nameof(SendLengthExceeded));
        }
    }
    public string SendLengthText => $"{SendText.Length}/67";
    public bool SendLengthExceeded => SendText.Length > 67;

    private string _threadSearch = "";
    public string ThreadSearch
    {
        get => _threadSearch;
        set { if (SetProperty(ref _threadSearch, value)) ThreadsView.Refresh(); }
    }

    private string _newChatCall = "";
    public string NewChatCall { get => _newChatCall; set => SetProperty(ref _newChatCall, value); }
    private string _unreadSummary = "";
    public string UnreadSummary { get => _unreadSummary; private set => SetProperty(ref _unreadSummary, value); }

    private string _testFrameText = "APRSlocus Station 测试";
    public string TestFrameText { get => _testFrameText; set => SetProperty(ref _testFrameText, value); }

    // ───────────── 数据包 ─────────────
    private string _packetSearch = "";
    public string PacketSearch
    {
        get => _packetSearch;
        set { if (SetProperty(ref _packetSearch, value)) PacketsView.Refresh(); }
    }
    private string _packetKindFilter = "全部";
    public string PacketKindFilter
    {
        get => _packetKindFilter;
        set { if (SetProperty(ref _packetKindFilter, value)) PacketsView.Refresh(); }
    }
    public string[] PacketKindFilters { get; } = { "全部", "位置", "消息", "气象", "状态", "遥测", "对象", "条目" };

    private bool _packetsPaused;
    public bool PacketsPaused
    {
        get => _packetsPaused;
        set { if (SetProperty(ref _packetsPaused, value)) { } }
    }

    // ───────────── 设置界面辅助 ─────────────
    public ObservableCollection<string> AudioInputDevices { get; }
    public ObservableCollection<string> AudioOutputDevices { get; }
    public ObservableCollection<string> SerialPorts { get; }
    public string[] PttModes { get; } = { "None", "SerialRts", "SerialDtr", "Hamlib" };
    public string[] AudioModes { get; } = { "VHF1200", "HF300" };
    public string[] PttModeDisplay { get; } = { "无（VOX）", "串口 RTS", "串口 DTR", "Hamlib (rigctld)" };
    public string[] AudioModeDisplay { get; } = { "VHF/UHF 1200 bd", "HF 300 bd" };

    public string SelectedAudioInput
    {
        get => Settings.AudioInputDevice ?? "(默认设备)";
        set => Settings.AudioInputDevice = value == "(默认设备)" ? null : value;
    }
    public string SelectedAudioOutput
    {
        get => Settings.AudioOutputDevice ?? "(默认设备)";
        set => Settings.AudioOutputDevice = value == "(默认设备)" ? null : value;
    }
    public string SelectedKissSerialPort
    {
        get => string.IsNullOrEmpty(Settings.KissSerialPort) ? "(无)" : Settings.KissSerialPort;
        set => Settings.KissSerialPort = value == "(无)" ? "" : value;
    }
    public string SelectedPttSerialPort
    {
        get => string.IsNullOrEmpty(Settings.PttSerialPort) ? "(无)" : Settings.PttSerialPort;
        set => Settings.PttSerialPort = value == "(无)" ? "" : value;
    }
    public string SelectedGpsSerialPort
    {
        get => string.IsNullOrEmpty(Settings.GpsSerialPort) ? "(无)" : Settings.GpsSerialPort;
        set => Settings.GpsSerialPort = value == "(无)" ? "" : value;
    }
    public string SelectedPttMode
    {
        get => Settings.PttMode switch
        {
            "SerialRts" => "串口 RTS",
            "SerialDtr" => "串口 DTR",
            "Hamlib (rigctld)" => "Hamlib",
            _ => "无（VOX）"
        };
        set => Settings.PttMode = value switch
        {
            "串口 RTS" => "SerialRts",
            "串口 DTR" => "SerialDtr",
            "Hamlib (rigctld)" => "Hamlib",
            _ => "None"
        };
    }
    public string SelectedAudioMode
    {
        get => Settings.AudioMode == "HF300" ? "HF 300 bd" : "VHF/UHF 1200 bd";
        set => Settings.AudioMode = value.StartsWith("HF", StringComparison.Ordinal) ? "HF300" : "VHF1200";
    }
    public string HamlibFrequencyMhz
    {
        get => (Settings.HamlibFrequencyHz / 1_000_000.0).ToString("0.000000");
        set
        {
            if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var mhz) && mhz > 0)
                Settings.HamlibFrequencyHz = (long)Math.Round(mhz * 1_000_000);
        }
    }
    public string PasscodeText => Settings.FullCallsign.Length == 0
        ? "—" : AprsPasscode.Compute(Settings.Callsign).ToString();
    public string MyCallDisplay => string.IsNullOrWhiteSpace(Settings.FullCallsign)
        ? Localization.Loc.T("未设置呼号") : Settings.FullCallsign;
    public bool IsFirstRun => string.IsNullOrWhiteSpace(Settings.FullCallsign);
    public string DataDirectory => _services.SettingsStore.Directory;
    public string SettingsPath => _services.SettingsStore.FilePath;
    public string DatabasePath => _services.SettingsStore.DataFile;
    public string RuntimeText => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
    public string OsText => System.Runtime.InteropServices.RuntimeInformation.OSDescription;
    public string WebView2Text
    {
        get
        {
            try { return "WebView2 " + Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch { return "WebView2 未检测到"; }
        }
    }
    public string TocallText => "APALOC / APRSLOCUS / APOLOCUS";
    public string AboutText =>
        $"APRSlocus Station {VersionText}\n" +
        $"{RuntimeText}\n{OsText}\n{WebView2Text}\n" +
        $"tocall: {TocallText}\n" +
        $"数据目录: {DataDirectory}\n" +
        $"配置文件: {SettingsPath}\n" +
        $"数据库: {DatabasePath}\n" +
        "License: GPL-3.0";
    public string VersionText => "v1.0.0";
    public string UptimeText { get; private set; } = "0m";

    // ───────────── 命令 ─────────────
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand BeaconNowCommand { get; }
    public AsyncRelayCommand SendMessageCommand { get; }
    public RelayCommand StartChatCommand { get; }
    public RelayCommand ClearPacketsCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public AsyncRelayCommand SaveSettingsCommand { get; }
    public AsyncRelayCommand ApplyHamlibCommand { get; }
    public AsyncRelayCommand TestHamlibPttCommand { get; }
    public RelayCommand ToggleFavoriteCommand { get; }
    public RelayCommand CenterSelectedCommand { get; }
    public RelayCommand SetMyPositionCommand { get; }
    public RelayCommand UseSelectedAsMyPositionCommand { get; }
    public RelayCommand CopyPositionCommand { get; }
    public RelayCommand OpenAprsFiCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand OpenWebsiteCommand { get; }
    public RelayCommand OpenGitHubCommand { get; }
    public RelayCommand CheckUpdateCommand { get; }
    public RelayCommand CopyAboutCommand { get; }
    public RelayCommand ResetOobeCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public AsyncRelayCommand ToggleAudioCommand { get; }
    public AsyncRelayCommand SendTestFrameCommand { get; }
    public RelayCommand<StationRow> SelectStationCommand { get; }
    public RelayCommand ClearFilterCommand { get; }
    public RelayCommand RefreshViewCommand { get; }

    // ───────────── 生命周期 ─────────────
    public void Start()
    {
        Settings = _services.Settings;
        _appliedTheme = Settings.Theme;
        _appliedLanguage = Settings.Language;
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(MyCallDisplay));
        _startedAt = DateTime.UtcNow;
        WireEvents();
        RefreshDevices();
        UpdatePositionText();
        UpdateConnectionState();
        ApplySort();
        StationsView.Refresh();
        foreach (var station in _services.Stations.Snapshot())
            UpsertRow(station);
        _uiTimer.Start();
        _slowTimer.Start();
        _mapTimer.Start();
        _clockTimer.Start();
        _ = InitializeAsync();
    }

    /// <summary>语言切换后刷新所有由 ViewModel 生成的本地化文本。</summary>
    public void RefreshLanguage()
    {
        UpdatePositionText();
        UpdateConnectionState();
        OnPropertyChanged(string.Empty);
        foreach (var row in StationRows) row.Refresh();
        StationsView.Refresh();
        foreach (var thread in Threads) thread.RefreshLanguage();
        foreach (var message in ChatMessages) message.RefreshLanguage();
    }

    private async Task InitializeAsync()
    {
        try
        {
            await _services.ApplyAsync(Settings, restartLinks: true, restartAudio: false).ConfigureAwait(true);
            if (Settings.AprsIsAutoConnect && !string.IsNullOrWhiteSpace(Settings.AprsIsHost) &&
                !string.IsNullOrWhiteSpace(Settings.FullCallsign))
            {
                await _services.Channels.StartLinksAsync().ConfigureAwait(true);
            }
            UpdateConnectionState();
        }
        catch (Exception ex)
        {
            SetStatus("初始化失败: " + ex.Message);
            _services.Logs.Error("启动", ex.Message);
        }
    }

    private void WireEvents()
    {
        _services.Stations.StationUpdated += (_, e) => _stationQueue.Enqueue(e.Station);
        _services.Packets.Added += (_, r) => _packetQueue.Enqueue(r);
        _services.Messages.MessageAdded += (_, m) => _messageQueue.Enqueue(m);
        _services.Messages.MessageUpdated += (_, m) => _messageUpdateQueue.Enqueue(m);
        _services.Logs.Added += (_, l) => _logQueue.Enqueue(l);
        _services.Channels.ChannelStatusChanged += (_, _) =>
            _dispatcher.BeginInvoke(new Action(UpdateConnectionState));
        _services.MyPositionChanged += (_, _) =>
            _dispatcher.BeginInvoke(new Action(() =>
            {
                UpdatePositionText();
                MyPositionChanged?.Invoke();
            }));
        _services.BeaconSent += (_, line) =>
            _dispatcher.BeginInvoke(new Action(() =>
            {
                _lastBeacon = DateTime.Now;
                OnPropertyChanged(nameof(LastBeaconText));
            }));
        _services.SettingsApplied += (_, _) =>
            _dispatcher.BeginInvoke(new Action(() =>
            {
                RefreshDevices();
                UpdateConnectionState();
            }));
        _services.SpectrumUpdated += (_, e) => SpectrumArrived?.Invoke(e);
        _services.AprsTt.DigitsUpdated += (_, digits) =>
            _dispatcher.BeginInvoke(new Action(() => DtmfDigits = digits));
        _services.Audio.LevelUpdated += (_, e) =>
            _dispatcher.BeginInvoke(new Action(() =>
            {
                AudioLevel = e.Level;
                AudioPeak = e.Peak;
                AudioSynced = e.Synced;
                AudioFrames = e.Frames;
                AudioBadFrames = e.BadFrames;
                OnPropertyChanged(nameof(AudioDemodStatus));
            }));
    }

    public void Shutdown()
    {
        _uiTimer.Stop();
        _slowTimer.Stop();
        _mapTimer.Stop();
        _clockTimer.Stop();
        _services.SaveSettings();
    }

    // ───────────── UI 刷新 ─────────────
    private void UiTick()
    {
        _tick++;
        var stations = 0;
        while (stations++ < 800 && _stationQueue.TryDequeue(out var station)) UpsertRow(station);

        if (!PacketsPaused)
        {
            var packets = 0;
            while (packets++ < 400 && _packetQueue.TryDequeue(out var record))
            {
                var row = new PacketRow(record);
                PacketRows.Insert(0, row);
                if (PacketRows.Count > 2000) PacketRows.RemoveAt(PacketRows.Count - 1);
            }
        }
        else
        {
            while (_packetQueue.TryDequeue(out _)) { }
        }

        var messages = 0;
        while (messages++ < 200 && _messageUpdateQueue.TryDequeue(out var updated)) UpdateChat(updated);
        messages = 0;
        while (messages++ < 200 && _messageQueue.TryDequeue(out var message)) AddChat(message);

        var logs = 0;
        while (logs++ < 300 && _logQueue.TryDequeue(out var log))
        {
            Logs.Insert(0, new LogRow(log));
            if (Logs.Count > 1500) Logs.RemoveAt(Logs.Count - 1);
        }

        if (_tick % 5 == 0)
        {
            PacketsPerMinute = _services.PacketsPerMinute;
            PacketsPerSecond = _services.PacketsPerSecond;
            PacketLogCount = _services.Packets.Count;
            OnPropertyChanged(nameof(PacketsPerSecond));
            OnPropertyChanged(nameof(RateText));
            UpdateCounts();
        }
    }

    private void SlowTick()
    {
        UpdateCounts();
        // 状态跨过在线窗口的台站需要刷新颜色/筛选
        var now = DateTime.UtcNow;
        foreach (var row in _rows.Values)
        {
            if (row.Station.EffectiveStatus != row.Status) row.Refresh();
        }
        if (_statusFilter != 0 || OnlineOnly) StationsView.Refresh();
        if (SelectedStation is not null)
        {
            OnPropertyChanged(nameof(SelectedStationWeather));
            OnPropertyChanged(nameof(SelectedStationTelemetry));
        }
        GpsConnected = _services.Gps.IsRunning;
        UptimeText = FormatUptime(DateTime.UtcNow - _startedAt);
        OnPropertyChanged(nameof(UptimeText));
        OnPropertyChanged(nameof(LastBeaconText));
        OnPropertyChanged(nameof(UtcClockText));
        UpdateThreadStationStates();

        _pruneTicks++;
        if (_pruneTicks >= 60)
        {
            _pruneTicks = 0;
            var removed = _services.Stations.Prune();
            if (removed > 0)
            {
                var stale = _rows.Values.Where(r => _services.Stations.Get(r.Call) is null).ToList();
                foreach (var r in stale)
                {
                    _rows.Remove(r.Call);
                    StationRows.Remove(r);
                }
            }
        }
    }

    private void UpdateCounts()
    {
        var all = _services.Stations.Snapshot();
        StationCount = all.Count;
        OnlineCount = 0;
        MovingCount = 0;
        foreach (var s in all)
        {
            var status = s.EffectiveStatus;
            if (status != StationStatus.Offline) OnlineCount++;
            if (status == StationStatus.Moving) MovingCount++;
        }
        VisibleCount = StationsView.Cast<object>().Count();
        OnPropertyChanged(nameof(StationCountText));
        OnPropertyChanged(nameof(OnlineCountText));
        OnPropertyChanged(nameof(MovingCountText));
    }

    private void UpdateClock()
    {
        ClockText = DateTime.Now.ToString("HH:mm:ss");
        OnPropertyChanged(nameof(UtcClockText));
    }

    private void UpsertRow(Station station)
    {
        if (!_rows.TryGetValue(station.Call, out var row))
        {
            row = new StationRow(station);
            _rows[station.Call] = row;
            StationRows.Add(row);
            if (SelectedStation is null && StationRows.Count == 1) SelectedStation = row;
        }
        else
        {
            row.Refresh();
        }
    }

    private bool FilterStation(object obj)
    {
        if (obj is not StationRow row) return false;
        var s = row.Station;
        if (OnlineOnly && !s.IsOnline) return false;
        switch (_statusFilter)
        {
            case 1 when !s.IsOnline: return false;
            case 2 when s.EffectiveStatus != StationStatus.Moving: return false;
            case 3 when !s.Favorite: return false;
            case 4 when !s.IsAprsLocusStation: return false;
        }
        if (TypeFilter != "全部" && row.TypeLabel != Localization.Loc.T(TypeFilter)) return false;
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            if (!(s.Call.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                  (s.Comment?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                  (s.Alias?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                  s.Grid.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                  (s.ToCall?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)))
                return false;
        }
        return true;
    }

    private void ApplySort()
    {
        StationsView.SortDescriptions.Clear();
        switch (SortMode)
        {
            case "呼号":
                StationsView.SortDescriptions.Add(new SortDescription(nameof(StationRow.Call), ListSortDirection.Ascending));
                break;
            case "距离":
                StationsView.SortDescriptions.Add(new SortDescription(nameof(StationRow.DistanceKm), ListSortDirection.Ascending));
                break;
            case "状态":
                StationsView.SortDescriptions.Add(new SortDescription(nameof(StationRow.Status), ListSortDirection.Ascending));
                StationsView.SortDescriptions.Add(new SortDescription(nameof(StationRow.LastHeard), ListSortDirection.Descending));
                break;
            default:
                StationsView.SortDescriptions.Add(new SortDescription(nameof(StationRow.LastHeard), ListSortDirection.Descending));
                break;
        }
        if (StationsView is ListCollectionView lcv)
        {
            lcv.IsLiveSorting = true;
        }
    }

    // ───────────── 台站选择 ─────────────
    public void SelectStationByCall(string? call)
    {
        if (string.IsNullOrWhiteSpace(call)) return;
        if (_rows.TryGetValue(call, out var row))
        {
            SelectedStation = row;
            NavigationRequested?.Invoke("map");
        }
    }

    private void SelectStationRow(StationRow? row)
    {
        if (row is null) return;
        SelectedStation = row;
        CenterMapRequested?.Invoke(row.Latitude, row.Longitude, 11);
    }

    private void CenterSelected()
    {
        if (SelectedStation is null) return;
        CenterMapRequested?.Invoke(SelectedStation.Latitude, SelectedStation.Longitude, 12);
    }

    private void ToggleFavorite()
    {
        if (SelectedStation is null) return;
        ToggleFavoriteByCall(SelectedStation.Call);
    }

    public void ToggleFavoriteByCall(string call)
    {
        var station = _services.Stations.Get(call);
        if (station is null) return;
        _services.ToggleFavorite(station);
        if (_rows.TryGetValue(call, out var row)) row.Favorite = station.Favorite;
        StationsView.Refresh();
    }

    public void OpenAprsFiFor(string call)
    {
        try
        {
            Process.Start(new ProcessStartInfo(
                $"https://aprs.fi/#!call=a%2F{Uri.EscapeDataString(call)}")
            { UseShellExecute = true });
        }
        catch { }
    }

    public void UseStationAsMyPosition(string call)
    {
        var station = _services.Stations.Get(call);
        if (station is null) return;
        SetMyPosition(station.Latitude, station.Longitude, station.AltitudeMeters);
    }

    private void UseSelectedAsMyPosition()
    {
        if (SelectedStation is null) return;
        SetMyPosition(SelectedStation.Latitude, SelectedStation.Longitude, SelectedStation.Station.AltitudeMeters);
    }

    public void SetMyPosition(double lat, double lon, double? alt = null)
    {
        _services.SetMyPosition(lat, lon, alt);
        ReferenceLatitude = lat;
        ReferenceLongitude = lon;
        StationRow.ReferenceLatitude = lat;
        StationRow.ReferenceLongitude = lon;
        InputLatitude = lat.ToString("F5");
        InputLongitude = lon.ToString("F5");
        foreach (var row in _rows.Values) row.Refresh();
        UpdatePositionText();
        MyPositionChanged?.Invoke();
        MapInvalidated?.Invoke();
    }

    private void SetMyPositionFromInputs()
    {
        if (!double.TryParse(InputLatitude, out var lat) || !double.TryParse(InputLongitude, out var lon))
        {
            SetStatus("经纬度格式不正确");
            return;
        }
        if (lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            SetStatus("经纬度超出范围");
            return;
        }
        SetMyPosition(lat, lon);
        SetStatus("本机位置已更新");
    }

    internal void SetMyPositionFromMap(double lat, double lon)
    {
        SetMyPosition(lat, lon);
        SetStatus($"已把本机位置设为 {lat:F5}, {lon:F5}");
    }

    private void UpdatePositionText()
    {
        var lat = _services.MyLatitude;
        var lon = _services.MyLongitude;
        if (lat is null || lon is null)
        {
            MyPositionText = Localization.Loc.T("未设置位置");
            MyGrid = "--";
        }
        else
        {
            MyPositionText = $"{lat:F5}, {lon:F5}";
            MyGrid = APRSlocus.Core.Geo.GeoMath.Maidenhead(lat.Value, lon.Value);
        }
        HasMyPositionChanged();
    }

    private void HasMyPositionChanged()
    {
        OnPropertyChanged(nameof(HasMyPosition));
    }

    private void CopyPosition()
    {
        if (SelectedStation is null) return;
        try { Clipboard.SetText(SelectedStation.PositionText); SetStatus("坐标已复制"); }
        catch { }
    }

    private void OpenAprsFi()
    {
        if (SelectedStation is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(
                $"https://aprs.fi/#!call=a%2F{Uri.EscapeDataString(SelectedStation.Call)}")
            { UseShellExecute = true });
        }
        catch { }
    }

    private async Task ApplyHamlibAsync()
    {
        var result = await Task.Run(() =>
        {
            var rig = new RigctldClient(Settings.HamlibHost, Settings.HamlibPort);
            var ok = rig.Apply(Settings.HamlibFrequencyHz, Settings.HamlibMode, out var error);
            return (ok, error);
        }).ConfigureAwait(true);

        SetStatus(result.ok
            ? Localization.Loc.T("Hamlib 频率与模式已应用")
            : Localization.Loc.T("Hamlib 连接失败") + ": " + result.error);
    }

    private async Task TestHamlibPttAsync()
    {
        var result = await Task.Run(() =>
        {
            var rig = new RigctldClient(Settings.HamlibHost, Settings.HamlibPort);
            var ok = rig.SetPtt(true, out var error);
            if (ok)
            {
                Thread.Sleep(350);
                rig.SetPtt(false, out _);
            }
            return (ok, error);
        }).ConfigureAwait(true);

        SetStatus(result.ok
            ? Localization.Loc.T("Hamlib PTT 测试完成")
            : Localization.Loc.T("Hamlib 连接失败") + ": " + result.error);
    }

    private void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo(_services.SettingsStore.Directory) { UseShellExecute = true }); }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    private void CopyAbout()
    {
        try { Clipboard.SetText(AboutText); Notify("关于信息已复制"); }
        catch { }
    }

    private void ResetOobe()
    {
        Settings.OobeDone = false;
        _services.SaveSettings();
        if (Application.Current is App app) app.ShowOnboarding();
    }

    // ───────────── 消息 ─────────────
    public void LoadThreads()
    {
        Threads.Clear();
        _threads.Clear();
        foreach (var group in _services.Messages.History
                     .GroupBy(m => m.Peer, StringComparer.OrdinalIgnoreCase)
                     .Select(g => new { Peer = g.Key, Last = g.OrderBy(m => m.Time).Last() })
                     .OrderByDescending(g => g.Last.Time))
        {
            var row = new ChatThreadRow(group.Peer);
            row.Update(group.Last);
            row.UpdateStation(_services.Stations.Get(group.Peer));
            Threads.Add(row);
            _threads[row.Peer] = row;
        }
        UpdateUnreadSummary();
    }

    private void LoadChatMessages(string peer)
    {
        ChatMessages.Clear();
        _chatRows.Clear();
        var list = _services.Messages.History
            .Where(m => string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Time)
            .TakeLast(500);
        foreach (var m in list)
        {
            var row = new ChatMessageRow(m);
            ChatMessages.Add(row);
            _chatRows.Add(row);
        }
        ChatChanged?.Invoke();
        ScrollToEndRequested?.Invoke();
    }

    public event Action? ScrollToEndRequested;

    private void AddChat(ChatMessage message)
    {
        var peer = message.Peer;
        if (!_threads.TryGetValue(peer, out var thread))
        {
            thread = new ChatThreadRow(peer);
            Threads.Insert(0, thread);
            _threads[peer] = thread;
        }
        thread.Update(message);
        thread.UpdateStation(_services.Stations.Get(peer));
        var index = Threads.IndexOf(thread);
        if (index > 0) Threads.Move(index, 0);

        if (SelectedThread is not null &&
            string.Equals(SelectedThread.Peer, peer, StringComparison.OrdinalIgnoreCase))
        {
            var row = new ChatMessageRow(message);
            ChatMessages.Add(row);
            _chatRows.Add(row);
            if (_chatRows.Count > 500)
            {
                var first = ChatMessages[0];
                ChatMessages.RemoveAt(0);
                _chatRows.Remove(first);
            }
            ScrollToEndRequested?.Invoke();
        }
        else if (message.Direction == MessageDirection.Incoming)
        {
            thread.Unread++;
        }

        UpdateUnreadSummary();
        ChatChanged?.Invoke();
    }

    private void UpdateChat(ChatMessage message)
    {
        foreach (var row in _chatRows)
        {
            if (ReferenceEquals(row.Message, message))
            {
                row.Refresh();
                break;
            }
        }
        if (_threads.TryGetValue(message.Peer, out var thread) && thread.HasUnread && SelectedThread?.Peer == message.Peer)
            thread.Unread = 0;
    }

    private void StartChat()
    {
        var call = NewChatCall.Trim().ToUpperInvariant();
        if (call.Length == 0) return;
        if (!_threads.TryGetValue(call, out var thread))
        {
            thread = new ChatThreadRow(call);
            thread.UpdateStation(_services.Stations.Get(call));
            Threads.Insert(0, thread);
            _threads[call] = thread;
        }
        SelectedThread = thread;
        NewChatCall = "";
        ChatChanged?.Invoke();
    }

    private async Task SendMessageAsync()
    {
        if (SelectedThread is null)
        {
            SetStatus("请先选择一个会话");
            return;
        }
        var text = SendText.Trim();
        if (text.Length == 0) return;
        if (text.Length > 67)
        {
            SetStatus("APRS 消息最多 67 个字符");
            return;
        }
        try
        {
            await _services.Messages.SendMessageAsync(SelectedThread.Peer, text, AprsChannel.Internal)
                .ConfigureAwait(true);
            SendText = "";
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message);
        }
    }

    private bool FilterThread(object obj)
    {
        if (obj is not ChatThreadRow row) return false;
        if (string.IsNullOrWhiteSpace(ThreadSearch)) return true;
        return row.Peer.Contains(ThreadSearch, StringComparison.OrdinalIgnoreCase) ||
               row.LastText.Contains(ThreadSearch, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateThreadStationStates()
    {
        foreach (var t in Threads) t.UpdateStation(_services.Stations.Get(t.Peer));
    }

    private void UpdateUnreadSummary()
    {
        var unread = Threads.Sum(t => t.Unread);
        UnreadSummary = unread == 0 ? "" : unread.ToString();
        OnPropertyChanged(nameof(UnreadSummary));
    }

    private void UpdateChatRow(ChatMessageRow row) => row.Refresh();

    private void RebuildChat()
    {
        if (SelectedThread is not null) LoadChatMessages(SelectedThread.Peer);
    }

    // ───────────── 数据包 ─────────────
    private bool FilterPacket(object obj)
    {
        if (obj is not PacketRow row) return false;
        if (PacketKindFilter != "全部" && row.Type != PacketKindFilter) return false;
        if (!string.IsNullOrWhiteSpace(PacketSearch))
        {
            var t = PacketSearch.Trim();
            if (!(row.Raw.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                  row.Source.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                  row.Summary.Contains(t, StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private void ClearPackets()
    {
        PacketRows.Clear();
        _services.Packets.Clear();
        PacketLogCount = 0;
    }

    // ───────────── 信标 / 连接 ─────────────
    public string LastBeaconText => _lastBeacon == DateTime.MinValue
        ? (Localization.Loc.IsEnglish ? "Never" : "尚未发送")
        : (Localization.Loc.IsEnglish ? $"Last {_lastBeacon:HH:mm:ss}" : $"上次 {_lastBeacon:HH:mm:ss}");

    private async Task BeaconNowAsync()
    {
        var ok = await _services.SendBeaconNowAsync().ConfigureAwait(true);
        SetStatus(ok ? "信标已发送" : "信标发送失败（检查位置和链路）");
    }

    private async Task ToggleAudioAsync()
    {
        try
        {
            if (_services.Audio.IsRunning)
            {
                _services.Audio.Stop();
                _services.Channels.AudioConnected = false;
                SetStatus("内置声卡已停止");
            }
            else
            {
                Settings.AudioEnabled = true;
                _services.Audio.Start(Settings);
                _services.Channels.AudioConnected = _services.Audio.IsRunning;
                _services.Channels.AudioTx = (line, ct) => _services.Audio.SendTnc2Async(line, ct);
                if (_services.Audio.IsRunning) SetStatus("内置声卡已启动，正在监听 AFSK");
                else SetStatus("声卡启动失败：" + (_services.Audio.LastError ?? "未知错误"));
            }
            AudioConnected = _services.Audio.IsRunning;
            UpdateConnectionState();
        }
        catch (Exception ex)
        {
            SetStatus("声卡操作失败: " + ex.Message);
        }
        await Task.CompletedTask;
    }

    private async Task SendTestFrameAsync()
    {
        if (string.IsNullOrWhiteSpace(Settings.FullCallsign))
        {
            SetStatus("请先设置呼号");
            return;
        }
        if (!_services.Audio.IsRunning)
        {
            SetStatus("请先启动内置声卡");
            return;
        }
        var text = string.IsNullOrWhiteSpace(TestFrameText) ? "APRSlocus Station test" : TestFrameText.Trim();
        var line = $"{Settings.FullCallsign}>{Settings.Destination}:>{text}";
        var ok = await _services.Channels.SendTnc2Async(line, AprsChannel.Audio).ConfigureAwait(true);
        SetStatus(ok ? "测试帧已送入声卡" : "测试帧发送失败");
    }

    private async Task ConnectToggleAsync()
    {
        try
        {
            if (AnyConnected || (_services.Channels.AprsIs?.State is LinkState.Connected or LinkState.Unverified))
                await _services.DisconnectAsync().ConfigureAwait(true);
            else
                await _services.ConnectAsync().ConfigureAwait(true);
            UpdateConnectionState();
        }
        catch (Exception ex)
        {
            SetStatus("连接失败: " + ex.Message);
        }
    }

    internal void UpdateConnectionState()
    {
        var channels = _services.Channels;
        var aprsState = channels.GetState(AprsChannel.AprsIs);
        var kissTcpState = channels.GetState(AprsChannel.KissTcp);
        var kissSerialState = channels.GetState(AprsChannel.KissSerial);
        AprsIsConnected = aprsState is LinkState.Connected or LinkState.Unverified;
        KissConnected = kissTcpState == LinkState.Connected || kissSerialState == LinkState.Connected;
        AudioConnected = _services.Audio.IsRunning;
        AnyConnected = AprsIsConnected || KissConnected || AudioConnected;

        AprsIsStatusDetail = aprsState switch
        {
            LinkState.Connected => Localization.Loc.T("已连接"),
            LinkState.Unverified => Localization.Loc.T("未验证"),
            LinkState.Connecting => Localization.Loc.T("连接中…"),
            LinkState.Error => Localization.Loc.T("错误"),
            _ => Localization.Loc.T("未连接")
        };
        KissStatusDetail = channels.KissTcp is null && channels.KissSerial is null
            ? Localization.Loc.T("未启用")
            : KissConnected ? Localization.Loc.T("已连接") : Localization.Loc.T("未连接");
        AudioStatusDetail = _services.Audio.IsRunning ? Localization.Loc.T("运行中") : Localization.Loc.T("未启用");

        var parts = new List<string>(3);
        if (AprsIsConnected) parts.Add("APRS-IS");
        if (KissConnected) parts.Add("KISS");
        if (AudioConnected) parts.Add("声卡");
        ConnectionSummary = parts.Count == 0
            ? Localization.Loc.T("未连接")
            : string.Join(" · ", parts) + (Localization.Loc.IsEnglish ? " online" : " 在线");

        OnPropertyChanged(nameof(AprsIsConnected));
        OnPropertyChanged(nameof(KissConnected));
        OnPropertyChanged(nameof(AudioConnected));
        OnPropertyChanged(nameof(AnyConnected));
        OnPropertyChanged(nameof(ConnectButtonText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(AprsIsStatusDetail));
        OnPropertyChanged(nameof(KissStatusDetail));
        OnPropertyChanged(nameof(AudioStatusDetail));
        OnPropertyChanged(nameof(AprsIsSummary));
        ConnectionChanged?.Invoke();
    }

    // ───────────── 设置 ─────────────
    /// <summary>关闭窗口前同步落盘，不重启链路。</summary>
    public void PersistSettings()
    {
        Settings.Callsign = Settings.Callsign.Trim().ToUpperInvariant();
        if (Settings.Callsign.Length == 0) return;
        if (Settings.AprsIsHost.Length > 0 && Settings.AprsIsPasscode < 0)
            Settings.AprsIsPasscode = AprsPasscode.Compute(Settings.Callsign);
        _services.SettingsStore.Save(Settings);
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var previousTheme = _appliedTheme;
            var previousLanguage = _appliedLanguage;
            Settings.Callsign = Settings.Callsign.Trim().ToUpperInvariant();
            if (Settings.Callsign.Length == 0)
            {
                SetStatus("呼号不能为空");
                return;
            }
            if (Settings.AprsIsHost.Length > 0 && Settings.AprsIsPasscode < 0)
                Settings.AprsIsPasscode = AprsPasscode.Compute(Settings.Callsign);

            await _services.ApplyAsync(Settings, restartLinks: true, restartAudio: true).ConfigureAwait(true);
            OnPropertyChanged(nameof(Settings));
            OnPropertyChanged(nameof(PasscodeText));
            OnPropertyChanged(nameof(MyCallDisplay));
            OnPropertyChanged(nameof(IsFirstRun));
            OnPropertyChanged(nameof(SelectedTheme));
            OnPropertyChanged(nameof(SelectedLanguage));
            OnPropertyChanged(nameof(ThemeGlyph));
            OnPropertyChanged(nameof(AprsTtStatus));
            OnPropertyChanged(nameof(DigipeaterStatus));
            OnPropertyChanged(nameof(MapStyle));
            OnPropertyChanged(nameof(MapDatum));
            OnPropertyChanged(nameof(Clustering));
            OnPropertyChanged(nameof(ShowLabels));
            OnPropertyChanged(nameof(AprsIsSummary));
            RefreshDevices();
            UpdateConnectionState();
            UpdatePositionText();
            ApplySort();
            StationsView.Refresh();
            MapSettingsChanged?.Invoke();
            SetStatus("设置已保存并应用");

            if (!string.Equals(previousLanguage, Settings.Language, StringComparison.OrdinalIgnoreCase))
            {
                _appliedLanguage = Settings.Language;
                _services.SaveSettings();
                if (Application.Current is App app) app.SwitchLanguage(Settings.Language);
            }
            else if (!string.Equals(previousTheme, Settings.Theme, StringComparison.OrdinalIgnoreCase))
            {
                _appliedTheme = Settings.Theme;
                Settings.MapStyle = Settings.Theme == "light" ? "light" : "dark";
                _services.SaveSettings();
                if (Application.Current is App app) app.SwitchTheme(Settings.Theme);
            }
        }
        catch (Exception ex)
        {
            SetStatus("保存失败: " + ex.Message);
        }
    }

    public void RefreshDevices()
    {
        AudioInputDevices.Clear();
        AudioInputDevices.Add("(默认设备)");
        foreach (var d in AudioTncService.GetInputDevices()) AudioInputDevices.Add(d);

        AudioOutputDevices.Clear();
        AudioOutputDevices.Add("(默认设备)");
        foreach (var d in AudioTncService.GetOutputDevices()) AudioOutputDevices.Add(d);

        SerialPorts.Clear();
        SerialPorts.Add("(无)");
        try
        {
            foreach (var p in System.IO.Ports.SerialPort.GetPortNames().OrderBy(x => x)) SerialPorts.Add(p);
        }
        catch { }

        InputLatitude = Settings.MyLatitude?.ToString("F5") ?? "";
        InputLongitude = Settings.MyLongitude?.ToString("F5") ?? "";
        OnPropertyChanged(nameof(AudioInputDevices));
        OnPropertyChanged(nameof(AudioOutputDevices));
        OnPropertyChanged(nameof(SerialPorts));
        OnPropertyChanged(nameof(PasscodeText));
        OnPropertyChanged(nameof(MyCallDisplay));
        OnPropertyChanged(nameof(AprsIsSummary));
        OnPropertyChanged(nameof(SelectedAudioInput));
        OnPropertyChanged(nameof(SelectedAudioOutput));
        OnPropertyChanged(nameof(SelectedKissSerialPort));
        OnPropertyChanged(nameof(SelectedPttSerialPort));
        OnPropertyChanged(nameof(SelectedGpsSerialPort));
        OnPropertyChanged(nameof(SelectedPttMode));
        OnPropertyChanged(nameof(SelectedAudioMode));
        OnPropertyChanged(nameof(AudioModeText));
    }

    // ───────────── 地图数据 ─────────────
    public string BuildStationPayload()
    {
        var sb = new System.Text.StringBuilder(256 * 1024);
        sb.Append("{\"type\":\"stations\",\"items\":[");
        var first = true;
        foreach (var row in _rows.Values)
        {
            var s = row.Station;
            if (Settings.MapShowOnlyOnline && !s.IsOnline) continue;
            if (Math.Abs(s.Latitude) < 0.00001 && Math.Abs(s.Longitude) < 0.00001) continue;
            if (!first) sb.Append(',');
            first = false;
            sb.Append('[');
            AppendJsonString(sb, s.Call);
            sb.Append(',').Append(s.Latitude.ToString("F6", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(',').Append(s.Longitude.ToString("F6", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(',');
            AppendJsonString(sb, s.EffectiveStatus switch
            {
                StationStatus.Online => "online",
                StationStatus.Moving => "moving",
                StationStatus.Stopped => "stopped",
                StationStatus.Emergency => "emergency",
                _ => "offline"
            });
            sb.Append(',');
            AppendJsonString(sb, s.Symbol);
            sb.Append(',');
            AppendJsonString(sb, string.IsNullOrWhiteSpace(s.Alias) ? s.Call : s.Alias);
            sb.Append(',').Append(s.Favorite ? '1' : '0');
            sb.Append(',');
            AppendJsonString(sb, Localization.Loc.T(s.TypeGroupLabel));
            sb.Append(',').Append((int)Math.Max(0, (DateTime.UtcNow - s.LastHeard).TotalSeconds));
            sb.Append(',').Append(s.SpeedKmh?.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "null");
            sb.Append(',').Append(s.AltitudeMeters?.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) ?? "null");
            sb.Append(',').Append(s.IsAprsLocusStation ? '1' : '0');
            sb.Append(',').Append(s.IsObject ? '1' : '0');
            sb.Append(',');
            AppendJsonString(sb, Truncate(s.Comment ?? "", 120));
            sb.Append(',');
            AppendJsonString(sb, s.Grid);
            sb.Append(',');
            AppendJsonString(sb, s.ToCall ?? "");
            sb.Append(',');
            AppendJsonString(sb, Truncate(s.Path ?? "", 120));
            sb.Append(',').Append(s.PacketCount);
            sb.Append(',');
            AppendJsonString(sb, s.SymbolTable);
            sb.Append(',');
            AppendJsonString(sb, s.Symbol);
            sb.Append(']');
        }
        sb.Append("]}");
        return sb.ToString();
    }

    public string BuildTrackPayload()
    {
        if (SelectedStation is null)
            return "{\"type\":\"track\",\"call\":\"\",\"points\":[]}";
        var s = SelectedStation.Station;
        var points = s.Track;
        var sb = new System.Text.StringBuilder(16 * points.Count + 64);
        sb.Append("{\"type\":\"track\",\"call\":");
        AppendJsonString(sb, s.Call);
        sb.Append(",\"points\":[");
        var first = true;
        foreach (var p in points)
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append('[').Append(p.Latitude.ToString("F6", System.Globalization.CultureInfo.InvariantCulture))
              .Append(',').Append(p.Longitude.ToString("F6", System.Globalization.CultureInfo.InvariantCulture)).Append(']');
        }
        sb.Append("]}");
        return sb.ToString();
    }

    public (double lat, double lon, string call)? GetMyPosition() =>
        ReferenceLatitude is not null && ReferenceLongitude is not null
            ? (ReferenceLatitude.Value, ReferenceLongitude.Value, Settings.FullCallsign)
            : null;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private static void AppendJsonString(System.Text.StringBuilder sb, string value)
    {
        sb.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    private string FormatTelemetry(AprsTelemetry t)
    {
        var parts = new List<string>();
        for (var i = 0; i < Math.Min(5, t.Analog.Count); i++)
        {
            var name = i < t.Parameters.Count && !string.IsNullOrWhiteSpace(t.Parameters[i])
                ? t.Parameters[i] : $"A{i + 1}";
            var unit = i < t.Units.Count ? t.Units[i] : "";
            parts.Add($"{name}={t.AnalogValue(i):F1}{unit}");
        }
        if (t.Bits.Length > 0) parts.Add("BITS=" + string.Concat(t.Bits.Select(b => b ? '1' : '0')));
        return string.Join(" · ", parts);
    }

    private void SetStatus(string message)
    {
        Notify(message);
    }

    public void Notify(string message)
    {
        message = Localization.Loc.TranslateDynamic(message);
        StatusMessage = message;
        StatusMessageVisible = true;
        _ = Task.Delay(6000).ContinueWith(_ => _dispatcher.BeginInvoke(new Action(() =>
        {
            if (StatusMessage == message) StatusMessageVisible = false;
        })));
    }

    public void OpenChatWith(string call)
    {
        if (string.IsNullOrWhiteSpace(call)) return;
        NewChatCall = call.Trim().ToUpperInvariant();
        StartChat();
        NavigationRequested?.Invoke("messages");
    }

    private static string FormatUptime(TimeSpan span)
    {
        if (span.TotalHours >= 24) return $"{(int)span.TotalDays}d {span.Hours}h";
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours}h {span.Minutes}m";
        return $"{span.Minutes}m";
    }

    internal void HandleMapClick(double lat, double lon)
    {
        // 地图空白处单击：交给 JS 的右键菜单处理
    }
}

/// <summary>设置下拉项的稳定值 + 本地化显示文本。</summary>
public sealed record SettingChoice(string Value, string Label);
