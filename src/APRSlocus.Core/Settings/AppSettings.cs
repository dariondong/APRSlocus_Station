using System.Text.Json;
using System.Text.Json.Serialization;

namespace APRSlocus.Core.Settings;

public sealed class AppSettings
{
    // 身份
    public string Callsign { get; set; } = "";
    public string Comment { get; set; } = "APRSlocus Station";
    public string SymbolTable { get; set; } = "/";
    public string Symbol { get; set; } = ">";
    public string Destination { get; set; } = "APALOC";
    public string Path { get; set; } = "WIDE1-1,WIDE2-1";

    // 我的位置（桌面端无 GPS 时手动设置；也用于 APRS-IS 过滤器中心）
    public double? MyLatitude { get; set; }
    public double? MyLongitude { get; set; }
    public double? MyAltitudeMeters { get; set; }
    public string? GpsSerialPort { get; set; }
    public int GpsBaudRate { get; set; } = 4800;
    public bool GpsEnabled { get; set; }

    // APRS-IS
    public string AprsIsHost { get; set; } = "";
    public int AprsIsPort { get; set; } = 14580;
    public bool AprsIsTls { get; set; }
    public bool AprsIsAutoConnect { get; set; } = true;
    public int AprsIsPasscode { get; set; } = -1;
    public string AprsIsFilter { get; set; } = "";
    public int FilterRadiusKm { get; set; } = 200;
    public bool AutoFilterFromPosition { get; set; } = true;

    // Dire Wolf / KISS
    public bool KissTcpEnabled { get; set; }
    public string KissTcpHost { get; set; } = "127.0.0.1";
    public int KissTcpPort { get; set; } = 8001;
    public bool KissSerialEnabled { get; set; }
    public string KissSerialPort { get; set; } = "COM3";
    public int KissSerialBaud { get; set; } = 9600;

    // 内置声卡 AFSK
    public bool AudioEnabled { get; set; }
    public string? AudioInputDevice { get; set; }
    public string? AudioOutputDevice { get; set; }
    public string AudioMode { get; set; } = "VHF1200"; // VHF1200 | HF300
    public int AudioTxDelayMs { get; set; } = 300;
    public double AudioAmplitude { get; set; } = 0.6;
    public string PttMode { get; set; } = "None"; // None | SerialRts | SerialDtr | Hamlib
    public string PttSerialPort { get; set; } = "";
    public bool AudioMonitor { get; set; }

    // Hamlib / rigctld 电台控制
    public string HamlibHost { get; set; } = "127.0.0.1";
    public int HamlibPort { get; set; } = 4532;
    public long HamlibFrequencyHz { get; set; } = 144800000;
    public string HamlibMode { get; set; } = "FM";

    // 消息
    public bool AutoAck { get; set; } = true;
    public bool AcceptOtherSsidMessages { get; set; } = true;
    public string DefaultTxChannel { get; set; } = "Auto";

    // 中继 / APRStt / 高级调制
    public bool DigipeaterEnabled { get; set; }
    public string DigipeaterAlias { get; set; } = "WIDE1";
    public int DigipeaterMaxHops { get; set; } = 2;
    public int DigipeaterDelayMs { get; set; } = 250;
    public int DigipeaterDupeSeconds { get; set; } = 30;
    public int DigipeaterRatePerMinute { get; set; } = 60;
    public bool AprsTtEnabled { get; set; }
    public double? AprsTtOriginLat { get; set; }
    public double? AprsTtOriginLon { get; set; }
    public double AprsTtGridKm { get; set; } = 1.609344;
    public string Fx25Mode { get; set; } = "Off"; // Off/16/32/64（外部 TNC / 实验）
    public bool Il2pEnabled { get; set; }
    public bool G3ruh9600 { get; set; }

    // 信标
    public bool BeaconEnabled { get; set; }
    public bool BeaconSmart { get; set; } = true;
    public int BeaconIntervalSeconds { get; set; } = 600;
    public bool BeaconIncludeSpeed { get; set; } = true;
    public bool BeaconIncludeAltitude { get; set; } = true;
    public int BeaconAmbiguity { get; set; }

    // 台站/日志
    public int OnlineWindowMinutes { get; set; } = 5;
    public int RetentionDays { get; set; } = 7;
    public int MaxStations { get; set; } = 100_000;
    public int MaxTrackPoints { get; set; } = 1000;
    public int PacketLogCapacity { get; set; } = 50_000;

    // 地图 / 界面
    public bool OobeDone { get; set; }
    public string Theme { get; set; } = "dark"; // dark | light
    public string MapStyle { get; set; } = "dark";
    public string MapEngine { get; set; } = "webview"; // webview | native
    public bool MapClustering { get; set; } = true;
    public bool MapShowLabels { get; set; } = true;
    public bool MapShowWeather { get; set; } = true;
    public bool MapShowOnlyOnline { get; set; }
    public double? MapLatitude { get; set; }
    public double? MapLongitude { get; set; }
    public int? MapZoom { get; set; }
    public bool ShowStatusBar { get; set; } = true;
    public string Language { get; set; } = "zh-CN";

    // iGate
    public bool RfToIsGate { get; set; }
    public string GateCallsign { get; set; } = "";

    [JsonIgnore]
    public string FullCallsign =>
        string.IsNullOrWhiteSpace(Callsign) ? "" :
        Callsign.Contains('-') ? Callsign.ToUpperInvariant() :
        Callsign.Trim().ToUpperInvariant();

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this))!;

    public void ApplyBeacon(Beacon.BeaconSettings b)
    {
        b.Callsign = FullCallsign;
        b.Destination = Destination;
        b.Path = Path;
        b.SymbolTable = SymbolTable;
        b.Symbol = Symbol;
        b.Comment = Comment;
        b.IncludeSpeedCourse = BeaconIncludeSpeed;
        b.IncludeAltitude = BeaconIncludeAltitude;
        b.Ambiguity = BeaconAmbiguity;
        b.SmartBeaconing = BeaconSmart;
        b.FixedIntervalSeconds = BeaconIntervalSeconds;
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly object _sync = new();

    public SettingsStore(string? directory = null)
    {
        Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APRSlocusStation");
        FilePath = Path.Combine(Directory, "settings.json");
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }
    public string FilePath { get; }
    public string DataFile => Path.Combine(Directory, "aprslocus.db");

    public AppSettings Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(FilePath)) return new AppSettings();
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch
            {
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
                return new AppSettings();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_sync)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, FilePath, true);
        }
    }
}
