using APRSlocus.Core.Aprs;
using APRSlocus.Core.Geo;
using APRSlocus.Core.Stations;
using APRSlocusStation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace APRSlocusStation.ViewModels;

/// <summary>台站列表行。只在字段变化时触发通知，避免高频刷新拖慢 UI。</summary>
public sealed class StationRow : ObservableObject
{
    public static double? ReferenceLatitude { get; set; }
    public static double? ReferenceLongitude { get; set; }

    private string _call = "";
    private string _comment = "";
    private string _statusText = "";
    private string _typeLabel = "";
    private string _symbol = ">";
    private string _symbolTable = "/";
    private string _distanceText = "--";
    private string _speedText = "--";
    private string _altitudeText = "--";
    private string _courseText = "--";
    private string _lastHeardText = "";
    private string _grid = "";
    private string _deviceText = "";
    private string _weatherText = "";
    private string _path = "";
    private string _toCall = "";
    private string _heardVia = "";
    private string _latText = "";
    private string _lonText = "";
    private string _positionText = "";
    private bool _favorite;
    private bool _isAprsLocus;
    private bool _isIss;
    private bool _isObject;
    private StationStatus _status = StationStatus.Offline;
    private int _ageSeconds;
    private long _packetCount;
    private double _distanceKm = double.MaxValue;
    private DateTime _lastHeard;

    public StationRow(Station station)
    {
        Station = station;
        Refresh();
    }

    public Station Station { get; private set; }

    public string Call { get => _call; private set => SetProperty(ref _call, value); }
    public string Comment { get => _comment; private set => SetProperty(ref _comment, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public string TypeLabel { get => _typeLabel; private set => SetProperty(ref _typeLabel, value); }
    public string Symbol { get => _symbol; private set => SetProperty(ref _symbol, value); }
    public string SymbolTable { get => _symbolTable; private set => SetProperty(ref _symbolTable, value); }
    public string DistanceText { get => _distanceText; private set => SetProperty(ref _distanceText, value); }
    public string SpeedText { get => _speedText; private set => SetProperty(ref _speedText, value); }
    public string AltitudeText { get => _altitudeText; private set => SetProperty(ref _altitudeText, value); }
    public string CourseText { get => _courseText; private set => SetProperty(ref _courseText, value); }
    public string LastHeardText { get => _lastHeardText; private set => SetProperty(ref _lastHeardText, value); }
    public string Grid { get => _grid; private set => SetProperty(ref _grid, value); }
    public string DeviceText { get => _deviceText; private set => SetProperty(ref _deviceText, value); }
    public string WeatherText { get => _weatherText; private set => SetProperty(ref _weatherText, value); }
    public string Path { get => _path; private set => SetProperty(ref _path, value); }
    public string ToCall { get => _toCall; private set => SetProperty(ref _toCall, value); }
    public string HeardVia { get => _heardVia; private set => SetProperty(ref _heardVia, value); }
    public string LatitudeText { get => _latText; private set => SetProperty(ref _latText, value); }
    public string LongitudeText { get => _lonText; private set => SetProperty(ref _lonText, value); }
    public string PositionText { get => _positionText; private set => SetProperty(ref _positionText, value); }
    public bool Favorite { get => _favorite; set { if (SetProperty(ref _favorite, value)) { Station.Favorite = value; OnPropertyChanged(nameof(FavoriteGlyph)); } } }
    public string FavoriteGlyph => Favorite ? "★" : "☆";
    public bool IsAprsLocus { get => _isAprsLocus; private set => SetProperty(ref _isAprsLocus, value); }
    public bool IsIss { get => _isIss; private set => SetProperty(ref _isIss, value); }
    public bool IsObject { get => _isObject; private set => SetProperty(ref _isObject, value); }
    public StationStatus Status { get => _status; private set => SetProperty(ref _status, value); }
    public int AgeSeconds { get => _ageSeconds; private set => SetProperty(ref _ageSeconds, value); }
    public long PacketCount { get => _packetCount; private set => SetProperty(ref _packetCount, value); }
    public double DistanceKm { get => _distanceKm; private set => SetProperty(ref _distanceKm, value); }
    public DateTime LastHeard { get => _lastHeard; private set => SetProperty(ref _lastHeard, value); }

    public double Latitude => Station.Latitude;
    public double Longitude => Station.Longitude;
    public bool IsOnline => Status != StationStatus.Offline;

    public string SymbolIconPath
    {
        get
        {
            var table = string.IsNullOrEmpty(SymbolTable) ? '/' : SymbolTable[0];
            var sym = string.IsNullOrEmpty(Symbol) ? '>' : Symbol[0];
            return $"pack://siteoforigin:,,,/Assets/Web/syms/{((int)table):x2}{((int)sym):x2}.png";
        }
    }

    public void Refresh()
    {
        var s = Station;
        Call = s.Call;
        Comment = s.Comment ?? "";
        var status = s.EffectiveStatus;
        Status = status;
        StatusText = Loc.T(status switch
        {
            StationStatus.Online => "在线",
            StationStatus.Moving => "移动",
            StationStatus.Stopped => "静止",
            StationStatus.Emergency => "紧急",
            _ => "离线"
        });
        TypeLabel = Loc.T(s.TypeGroupLabel);
        Symbol = s.Symbol;
        SymbolTable = s.SymbolTable;
        OnPropertyChanged(nameof(SymbolIconPath));
        Grid = s.Grid;
        Favorite = s.Favorite;
        IsAprsLocus = s.IsAprsLocusStation;
        IsIss = s.IsIss;
        IsObject = s.IsObject;
        PacketCount = s.PacketCount;
        LastHeard = s.LastHeard;
        AgeSeconds = (int)Math.Max(0, (DateTime.UtcNow - s.LastHeard).TotalSeconds);
        LastHeardText = Loc.IsEnglish
            ? (AgeSeconds < 60 ? $"{AgeSeconds}s" : AgeSeconds < 3600 ? $"{AgeSeconds / 60}m" : AgeSeconds < 86400 ? $"{AgeSeconds / 3600}h" : $"{AgeSeconds / 86400}d")
            : (AgeSeconds < 60 ? $"{AgeSeconds}秒" : AgeSeconds < 3600 ? $"{AgeSeconds / 60}分" : AgeSeconds < 86400 ? $"{AgeSeconds / 3600}时" : $"{AgeSeconds / 86400}天");

        LatitudeText = s.Latitude.ToString("F5");
        LongitudeText = s.Longitude.ToString("F5");
        PositionText = $"{LatitudeText}, {LongitudeText}";
        SpeedText = s.SpeedKmh is null ? "--" : $"{s.SpeedKmh:F0} km/h";
        AltitudeText = s.AltitudeMeters is null ? "--" : $"{s.AltitudeMeters:F0} m";
        CourseText = s.CourseDegrees is null ? "--" : $"{s.CourseDegrees:F0}°";
        Path = string.IsNullOrEmpty(s.Path) ? "--" : s.Path;
        ToCall = string.IsNullOrEmpty(s.ToCall) ? "--" : s.ToCall!;
        HeardVia = s.HeardVia switch
        {
            AprsChannel.AprsIs => "APRS-IS",
            AprsChannel.KissTcp => "KISS TCP",
            AprsChannel.KissSerial => Loc.T("串口"),
            AprsChannel.Audio => Loc.T("声卡"),
            _ => Loc.T("内置")
        };
        var device = AprsDeviceRegistry.Lookup(s.ToCall);
        DeviceText = device?.DisplayName ?? "";

        if (ReferenceLatitude is not null && ReferenceLongitude is not null)
        {
            var km = GeoMath.DistanceKm(ReferenceLatitude.Value, ReferenceLongitude.Value, s.Latitude, s.Longitude);
            DistanceKm = km;
            var bearing = GeoMath.Bearing(ReferenceLatitude.Value, ReferenceLongitude.Value, s.Latitude, s.Longitude);
            DistanceText = km < 1 ? $"{km * 1000:F0} m" : $"{km:F1} km";
            CourseText = s.CourseDegrees is null ? $"{bearing:F0}°" : $"{s.CourseDegrees:F0}°";
        }
        else
        {
            DistanceKm = double.MaxValue;
            DistanceText = "--";
        }

        WeatherText = s.Weather is null ? "" : FormatWeather(s.Weather);
    }

    public static string FormatWeather(AprsWeather w)
    {
        var parts = new List<string>(5);
        if (w.TemperatureC is not null) parts.Add($"{w.TemperatureC:F1}°C");
        if (w.WindDirection is not null && w.WindSpeedKmh is not null)
            parts.Add($"{Loc.T("风")} {w.WindDirection:F0}° {w.WindSpeedKmh:F0} km/h");
        if (w.WindGustKmh is not null) parts.Add($"{Loc.T("阵风")} {w.WindGustKmh:F0}");
        if (w.HumidityPercent is not null) parts.Add($"{Loc.T("湿度")} {w.HumidityPercent:F0}%");
        if (w.PressureHpa is not null) parts.Add($"{w.PressureHpa:F1} hPa");
        if (w.RainLastHourMm is not null) parts.Add($"{Loc.T("雨")} {w.RainLastHourMm:F1} mm");
        return string.Join(" · ", parts);
    }

    public override string ToString() => Call;
}
