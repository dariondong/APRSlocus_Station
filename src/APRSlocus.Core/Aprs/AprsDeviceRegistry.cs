namespace APRSlocus.Core.Aprs;

public sealed record AprsDeviceInfo(
    string ToCall,
    string Vendor,
    string Model,
    string ClassKey,
    string ClassLabel)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Model) ? Vendor : $"{Vendor} {Model}";
}

/// <summary>
/// 目的呼号（tocall）设备识别。收录常见 APRS 软件/终端前缀；
/// 完整库可由 APRS-IS 的 aprs-deviceid 数据扩展。
/// </summary>
public static class AprsDeviceRegistry
{
    private static readonly (string Prefix, AprsDeviceInfo Info)[] Entries =
    {
        ("APRSLOCUS", new("APRSLOCUS", "APRSlocus", "", "software", "软件")),
        ("APOLOCUS", new("APOLOCUS", "APRSlocus", "", "software", "软件")),
        ("APALOC", new("APALOC", "APRSlocus", "", "software", "软件")),
        ("APRSDROID", new("APRSDROID", "APRSdroid", "", "app", "手机应用")),
        ("APDW", new("APDW", "Dire Wolf", "", "software", "软件 TNC")),
        ("APRX", new("APRX", "APRX", "", "igate", "iGate")),
        ("APX", new("APX", "Xastir", "", "software", "软件")),
        ("APZ", new("APZ", "UI-View", "", "software", "软件")),
        ("APN", new("APN", "Kenwood", "", "rig", "车台/手台")),
        ("APK", new("APK", "Kenwood", "TH-D74", "ht", "手台")),
        ("APJ", new("APJ", "Kenwood", "TH-D7", "ht", "手台")),
        ("APY", new("APY", "Yaesu", "", "rig", "车台/手台")),
        ("API", new("API", "Icom", "", "rig", "车台/手台")),
        ("AP4R", new("AP4R", "APRS4R", "", "software", "软件")),
        ("APMI", new("APMI", "APRSISCE/32", "", "software", "软件")),
        ("APWW", new("APWW", "Winlink", "", "software", "软件")),
        ("APAGW", new("APAGW", "AGWPE", "", "software", "软件 TNC")),
        ("APU", new("APU", "UI-View", "", "software", "软件")),
        ("APTT", new("APTT", "APRStt", "", "software", "网关")),
        ("APOS", new("APOS", "OpenTracker", "", "tracker", "跟踪器")),
        ("APT", new("APT", "TinyTrak", "", "tracker", "跟踪器")),
        ("APB", new("APB", "Byonics", "", "tracker", "跟踪器")),
        ("APR", new("APR", "APRS", "", "other", "通用")),
    };

    static AprsDeviceRegistry()
    {
        Array.Sort(Entries, (a, b) => b.Prefix.Length.CompareTo(a.Prefix.Length));
    }

    public static AprsDeviceInfo? Lookup(string? toCall)
    {
        if (string.IsNullOrWhiteSpace(toCall)) return null;
        var t = toCall.Trim().ToUpperInvariant();
        foreach (var (prefix, info) in Entries)
        {
            if (t.StartsWith(prefix, StringComparison.Ordinal)) return info with { ToCall = t };
        }
        return null;
    }
}
