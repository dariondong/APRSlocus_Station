using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace APRSlocusStation.Localization;

/// <summary>
/// 轻量中英文本地化。英文通过静态字典 + 视觉树翻译实现；
/// 切换语言时重建主窗口，数据与链路保持不变。
/// </summary>
public static class Loc
{
    public static string Language { get; set; } = "zh-CN";
    public static bool IsEnglish => Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // 主界面 / 通用
        ["地图"] = "Map",
        ["台站"] = "Stations",
        ["消息"] = "Messages",
        ["数据包"] = "Packets",
        ["调制"] = "Modem",
        ["设置"] = "Settings",
        ["连接"] = "Connect",
        ["断开"] = "Disconnect",
        ["信标"] = "Beacon",
        ["搜索"] = "Search",
        ["全部"] = "All",
        ["在线"] = "Online",
        ["移动"] = "Moving",
        ["静止"] = "Stopped",
        ["紧急"] = "Emergency",
        ["离线"] = "Offline",
        ["收藏"] = "Favorites",
        ["类型"] = "Type",
        ["距离"] = "Distance",
        ["速度"] = "Speed",
        ["高度"] = "Altitude",
        ["最后"] = "Last",
        ["备注"] = "Comment",
        ["未连接"] = "Disconnected",
        ["已连接"] = "Connected",
        ["连接中…"] = "Connecting…",
        ["未验证"] = "Unverified",
        ["未设置位置"] = "No position",
        ["未设置呼号"] = "No callsign",
        ["未配置服务器"] = "Not configured",
        ["连接设置"] = "Connection settings",
        ["无位置"] = "No position",
        ["发送中…"] = "Sending…",
        ["✓ 已送达"] = "✓ Delivered",
        ["我: "] = "Me: ",
        ["台站数"] = "stations",
        ["包"] = "pkt",
        ["包/分"] = "pkt/min",
        ["清除筛选"] = "Clear filters",
        ["台站信息"] = "Station details",
        ["关闭详情"] = "Close details",
        ["搜索呼号、备注、网格"] = "Search callsign, comment, grid",
        ["暂无台站"] = "No stations",
        ["连接 APRS-IS 或 KISS TNC 后，收到的台站会显示在这里。"] =
            "Stations will appear here after connecting to APRS-IS or a KISS TNC.",
        ["参考位置"] = "Reference position",
        ["显示"] = "Display",
        ["双击定位"] = "Double-click to locate",
        ["从左侧选择会话，或输入呼号新建会话"] = "Select a conversation or enter a callsign.",

        // 地图侧栏 / 详情
        ["搜索"] = "Search",
        ["APRSlocus"] = "APRSlocus",
        ["移动"] = "Moving",
        ["收藏"] = "Favorites",
        ["在线"] = "Online",
        ["台站"] = "Stations",
        ["实时"] = "Live",
        ["聚合"] = "Cluster",
        ["标签"] = "Labels",
        ["跟随选中台站"] = "Follow selection",
        ["已关闭跟随"] = "Follow disabled",
        ["尚未设置本机位置"] = "No position configured",
        ["发消息"] = "Message",
        ["设为我的位置"] = "Set as my position",
        ["复制坐标"] = "Copy coordinates",
        ["居中"] = "Center",
        ["坐标"] = "Coordinates",
        ["路径"] = "Path",
        ["转发路径"] = "Path",
        ["报文"] = "Packets",
        ["气象"] = "Weather",
        ["风"] = "Wind",
        ["阵风"] = "Gust",
        ["湿度"] = "Humidity",
        ["雨"] = "Rain",
        ["遥测"] = "Telemetry",
        ["距离"] = "Distance",
        ["速度"] = "Speed",
        ["高度"] = "Altitude",
        ["航向"] = "Course",
        ["网格"] = "Grid",
        ["目的 tocall"] = "Destination tocall",
        ["设置"] = "Settings",

        // 设置中心
        ["电台"] = "Radio",
        ["定位上报"] = "Location",
        ["连接"] = "Connection",
        ["设备"] = "Device",
        ["清除筛选"] = "Clear filters",
        ["台站信息"] = "Station details",
        ["关闭详情"] = "Close details",
        ["搜索呼号、备注、网格"] = "Search callsign, comment, grid",
        ["暂无台站"] = "No stations",
        ["连接 APRS-IS 或 KISS TNC 后，收到的台站会显示在这里。"] =
            "Stations will appear here after connecting to APRS-IS or a KISS TNC.",
        ["参考位置"] = "Reference position",
        ["显示"] = "Display",
        ["界面语言"] = "Language",
        ["串口"] = "Serial",
        ["声卡"] = "Audio",
        ["声卡 · PTT · APRS-IS · KISS"] = "Audio · PTT · APRS-IS · KISS",
        ["声卡未启动"] = "Audio not started",
        ["在左侧选择设备后点击「启动 / 停止」"] = "Select devices on the left, then start / stop.",
        ["Bell 202 AFSK · 1200 / 2200 Hz"] = "Bell 202 AFSK · 1200 / 2200 Hz",
        ["内置"] = "Internal",
        ["错误"] = "Error",
        ["高级"] = "Advanced",
        ["数据"] = "Data",
        ["关于"] = "About",
        ["‹ 返回"] = "‹ Back",
        ["返回"] = "Back",
        ["呼号 · SSID · 符号"] = "Callsign · SSID · symbol",
        ["GPS · 信标 · 高度"] = "GPS · beacon · altitude",
        ["服务器 · 过滤 · KISS"] = "Server · filter · KISS",
        ["声卡 · PTT · 调制"] = "Audio · PTT · modem",
        ["主题 · 地图 · 台站窗口"] = "Theme · map · station window",
        ["中继 · APRStt · iGate"] = "Digipeater · APRStt · iGate",
        ["缓存 · 保留 · 数据目录"] = "Cache · retention · data folder",
        ["版本 · 数据目录 · 作者"] = "Version · data · author",
        ["身份与信标格式"] = "Station identity",
        ["呼号 / SSID"] = "Callsign / SSID",
        ["位置备注"] = "Position comment",
        ["中继路径（射频发送）"] = "Digipeater path (RF)",
        ["符号表"] = "Symbol table",
        ["符号"] = "Symbol",
        ["选择图标"] = "Choose icon",
        ["自定义图标"] = "Custom icon",
        ["选择台站图标"] = "Choose station icon",
        ["我的位置"] = "My position",
        ["纬度"] = "Latitude",
        ["经度"] = "Longitude",
        ["海拔 (m)"] = "Altitude (m)",
        ["应用位置"] = "Apply position",
        ["启用 GPS"] = "Enable GPS",
        ["位置信标"] = "Position beacon",
        ["启用自动信标"] = "Enable auto beacon",
        ["包含速度/航向"] = "Include speed/course",
        ["包含高度"] = "Include altitude",
        ["固定间隔 (秒)"] = "Fixed interval (s)",
        ["位置模糊 (0–4)"] = "Ambiguity (0–4)",
        ["上次发送"] = "Last sent",
        ["APRS-IS"] = "APRS-IS",
        ["服务器"] = "Server",
        ["端口"] = "Port",
        ["自动连接"] = "Auto-connect",
        ["服务端过滤"] = "Server filter",
        ["过滤半径 (km)"] = "Filter radius (km)",
        ["Passcode"] = "Passcode",
        ["外部 TNC（KISS）"] = "External TNC (KISS)",
        ["启用 KISS TCP"] = "Enable KISS TCP",
        ["串口 KISS"] = "Serial KISS",
        ["外部 TNC 使用 9600 G3RUH"] = "External TNC uses 9600 G3RUH",
        ["内置声卡 AFSK"] = "Built-in audio AFSK",
        ["输入设备"] = "Input device",
        ["输出设备"] = "Output device",
        ["模式"] = "Mode",
        ["PTT"] = "PTT",
        ["PTT 方式"] = "PTT mode",
        ["PTT 串口"] = "PTT serial port",
        ["Hamlib 电台控制"] = "Hamlib rig control",
        ["主机"] = "Host",
        ["频率 (MHz)"] = "Frequency (MHz)",
        ["应用频率与模式"] = "Apply frequency & mode",
        ["测试 PTT"] = "Test PTT",
        ["Hamlib 频率与模式已应用"] = "Hamlib frequency & mode applied",
        ["Hamlib 连接失败"] = "Hamlib connection failed",
        ["Hamlib PTT 测试完成"] = "Hamlib PTT test complete",
        ["需先启动 rigctld（默认 127.0.0.1:4532）；PTT 方式选择 Hamlib 后使用。"] =
            "Start rigctld first (default 127.0.0.1:4532); select Hamlib as the PTT mode.",
        ["发射前导 (ms)"] = "TX delay (ms)",
        ["输出幅度 (0–1)"] = "Output level (0–1)",
        ["启用内置声卡"] = "Enable built-in audio",
        ["调制与 FEC"] = "Modem & FEC",
        ["界面与地图"] = "Appearance & map",
        ["界面主题"] = "Theme",
        ["地图样式"] = "Map style",
        ["地图引擎"] = "Map engine",
        ["台站聚合"] = "Cluster stations",
        ["显示呼号标签"] = "Show callsign labels",
        ["地图仅显示在线"] = "Show online only",
        ["台站窗口与缓存"] = "Station window & cache",
        ["在线窗口 (分钟)"] = "Online window (min)",
        ["台站保留 (天)"] = "Retention (days)",
        ["最大台站数"] = "Max stations",
        ["单台轨迹点上限"] = "Max track points",
        ["报文缓存条数"] = "Packet cache",
        ["数字中继（Digipeater）"] = "Digipeater",
        ["启用中继"] = "Enable digipeater",
        ["别名"] = "Alias",
        ["最大跳数"] = "Max hops",
        ["延迟 (ms)"] = "Delay (ms)",
        ["去重窗口 (秒)"] = "Duplicate window (s)",
        ["每分钟上限"] = "Rate per minute",
        ["APRStt（DTMF）"] = "APRStt (DTMF)",
        ["启用 APRStt"] = "Enable APRStt",
        ["网关纬度"] = "Gateway latitude",
        ["网关经度"] = "Gateway longitude",
        ["网格单位 (km)"] = "Grid unit (km)",
        ["最近 DTMF"] = "Last DTMF",
        ["射频 → 互联网网关"] = "RF → Internet gateway",
        ["启用 RF → APRS-IS 转递"] = "Enable RF → APRS-IS",
        ["网关呼号"] = "Gateway callsign",
        ["本地数据"] = "Local data",
        ["打开数据目录"] = "Open data folder",
        ["清空报文"] = "Clear packets",
        ["清空日志"] = "Clear logs",
        ["关于 APRSlocus Station"] = "About APRSlocus Station",
        ["版本"] = "Version",
        ["项目信息"] = "Project",
        ["作者"] = "Author",
        ["许可"] = "License",
        ["链接与更新"] = "Links & updates",
        ["官网"] = "Website",
        ["检查更新"] = "Check updates",
        ["数据位置"] = "Data locations",
        ["数据目录"] = "Data folder",
        ["配置文件"] = "Settings file",
        ["数据库"] = "Database",
        ["复制关于信息"] = "Copy about info",
        ["致谢"] = "Acknowledgements",
        ["重新运行首次设置向导"] = "Run setup wizard again",
        ["运行环境"] = "Runtime",
        ["项目信息"] = "Project",
        ["选择台站图标"] = "Choose station icon",
        ["当前"] = "Current",
        ["取消"] = "Cancel",
        ["使用此图标"] = "Use this icon",
        ["移动"] = "Mobile",
        ["固定"] = "Fixed",
        ["基础设施"] = "Infrastructure",
        ["其他"] = "Other",
        ["汽车"] = "Car",
        ["固定台"] = "Fixed station",
        ["人员"] = "Person",
        ["数字中继"] = "Digipeater",
        ["中继台"] = "Repeater",
        ["网关"] = "Gateway",
        ["气象站"] = "Weather station",
        ["紧急"] = "Emergency",
        ["卫星"] = "Satellite",

        // OOBE
        ["欢迎"] = "Welcome",
        ["主题与基本说明"] = "Theme & overview",
        ["电台身份"] = "Station identity",
        ["我的位置"] = "My position",
        ["经纬度 / 海拔（可选）"] = "Latitude / longitude (optional)",
        ["连接 APRS-IS"] = "Connect to APRS-IS",
        ["服务器 · 过滤 · Passcode"] = "Server · filter · passcode",
        ["完成"] = "Finish",
        ["确认并启动"] = "Confirm & start",
        ["欢迎使用 APRSlocus Station"] = "Welcome to APRSlocus Station",
        ["几步完成呼号、位置与连接设置。"] = "A few steps to set your callsign, location and connection.",
        ["你的电台身份"] = "Your station identity",
        ["呼号用于 APRS 报文；SSID 可选。"] = "Callsign for APRS packets; SSID is optional.",
        ["你的位置"] = "Your location",
        ["用于地图上的“我的位置”，可以留空。"] = "Used for “My position” on the map. Optional.",
        ["准备就绪"] = "Ready",
        ["确认信息后即可开始。"] = "Confirm and start.",
        ["界面主题"] = "Theme",
        ["深色"] = "Dark",
        ["白色"] = "Light",
        ["稍后可以在「设置 → 显示」中修改。"] = "You can change this later in Settings → Display.",
        ["呼号"] = "Callsign",
        ["位置备注"] = "Position comment",
        ["信标符号"] = "Beacon symbol",
        ["下一步"] = "Next",
        ["上一步"] = "Back",
        ["跳过"] = "Skip",
        ["完成并启动"] = "Finish & start",
        ["APRSlocus Station 是 APRSlocus 的桌面客户端，支持 APRS-IS、KISS TNC 与内置 AFSK 声卡。"] =
            "APRSlocus Station is the desktop client for APRSlocus, with APRS-IS, KISS TNC and a built-in AFSK soundmodem.",
        ["所有设置保存在本机，不预置任何服务器地址。"] = "All settings are stored locally; no server is preconfigured.",
        ["Passcode 会按呼号自动计算，无需手动填写。"] = "Passcode is derived from your callsign automatically.",
        ["当前呼号"] = "Current callsign",
        ["即将开始"] = "Ready to start",
        ["位置"] = "Position",
        ["主题"] = "Theme",
        ["未填写"] = "Not set",
        ["未设置"] = "Not set",
        ["未配置（仅本地）"] = "Not configured (local only)",

        // 消息 / 数据包 / 调制
        ["新会话"] = "New conversation",
        ["输入消息"] = "Type a message",
        ["自动 ACK"] = "Auto ACK",
        ["发送"] = "Send",
        ["发送中"] = "Sending",
        ["已送达"] = "Delivered",
        ["未确认"] = "Unconfirmed",
        ["已接收"] = "Received",
        ["被拒绝"] = "Rejected",
        ["缓存"] = "Cache",
        ["暂停滚动"] = "Pause",
        ["清空"] = "Clear",
        ["时间"] = "Time",
        ["源呼号"] = "Source",
        ["链路"] = "Link",
        ["摘要"] = "Summary",
        ["复制原文"] = "Copy raw",
        ["选择一条报文查看原始内容"] = "Select a packet to view the raw content.",
        ["调制解调器"] = "Modem",
        ["信号监视"] = "Signal monitor",
        ["启动 / 停止"] = "Start / Stop",
        ["应用"] = "Apply",
        ["连接 / 断开"] = "Connect / Disconnect",
        ["刷新设备"] = "Refresh devices",
        ["重新载入"] = "Reload",
        ["保存并应用"] = "Save & apply",
        ["立即发送一次位置信标"] = "Send a position beacon now",
        ["KISS TNC"] = "KISS TNC",
        ["KISS TCP"] = "KISS TCP",
        ["保存并连接"] = "Save & connect",
        ["有效帧"] = "Good frames",
        ["坏帧"] = "Bad frames",
        ["峰值"] = "Peak",
        ["接收电平"] = "RX level",
        ["发送测试帧"] = "Send test frame",
        ["未运行"] = "Stopped",
        ["监听中"] = "Listening",
        ["已锁定"] = "Locked",
        ["VHF/UHF 1200 bd"] = "VHF/UHF 1200 bd",
        ["HF 300 bd"] = "HF 300 bd",
        ["未启用"] = "Disabled",
        ["运行中"] = "Running",
        ["声卡在线"] = "Audio online",
        ["APRS-IS 在线"] = "APRS-IS online",

        // 其他
        ["显示呼号标签"] = "Show labels",
        ["地图定位"] = "Show on map",
        ["复制坐标"] = "Copy coordinates",
        ["累计收到 {0} 条报文"] = "{0} packets received",
        ["上次发送"] = "Last sent",
        ["作者：Darion (BG7LZQ)"] = "Author: Darion (BG7LZQ)",
        ["当前"] = "Current",
        ["APRSlocus Station"] = "APRSlocus Station",
        ["桌面 APRS 客户端"] = "Desktop APRS client",
        ["首次设置向导"] = "First-run setup",
        ["版本 {0} · GPL-3.0"] = "Version {0} · GPL-3.0",
        ["官方 APRS 符号集 · 3,571 个 PNG"] = "Official APRS symbol set · 3,571 PNG",
        ["GNU General Public License v3.0"] = "GNU General Public License v3.0",
        ["Dire Wolf 仅作为 DSP 与协议设计参考，本项目不包含其代码或二进制。"] =
            "Dire Wolf was used only as a DSP/protocol reference; its code and binaries are not included.",
        ["APRS 符号集 · MapLibre GL · WebView2 · NAudio · .NET 8 · SQLite"] =
            "APRS symbol set · MapLibre GL · WebView2 · NAudio · .NET 8 · SQLite"
    };

    public static string T(string chinese)
    {
        if (!IsEnglish || string.IsNullOrEmpty(chinese)) return chinese;
        if (En.TryGetValue(chinese, out var translated)) return translated;
        return TranslateDynamic(chinese);
    }

    public static string TranslateDynamic(string text)
    {
        if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
        var s = Regex.Replace(text, @"^显示 (\d+) 个$", "Showing $1");
        s = Regex.Replace(s, @"^(\d+) 在线$", "$1 online");
        s = Regex.Replace(s, @"^(\d+) 移动$", "$1 moving");
        s = Regex.Replace(s, @"^(\d+) 台站$", "$1 stations");
        s = Regex.Replace(s, @"^(\d+) 包/分$", "$1 pkt/min");
        s = Regex.Replace(s, @"^(\d+) 秒前$", "$1 s ago");
        s = Regex.Replace(s, @"^(\d+) 分前$", "$1 min ago");
        s = Regex.Replace(s, @"^(\d+) 小时前$", "$1 h ago");
        s = Regex.Replace(s, @"^(\d+) 天前$", "$1 d ago");
        s = Regex.Replace(s, @"^已连接 (.+)$", "Connected to $1");
        s = Regex.Replace(s, @"^(\d+) 条$", "$1 packets");
        s = Regex.Replace(s, @"^显示 (\d+) 个台站$", "Showing $1 stations");
        return s;
    }

    /// <summary>翻译已加载的 WPF 视觉树中的静态文字。</summary>
    public static void ApplyTo(DependencyObject? root)
    {
        if (!IsEnglish || root is null) return;
        var visited = new HashSet<DependencyObject>();
        Walk(root, visited);
    }

    private static readonly ConditionalWeakTable<DependencyObject, string> Originals = new();

    /// <summary>忘记某个元素的原文缓存（用于代码动态改写文本后重新翻译）。</summary>
    public static void Forget(DependencyObject node)
    {
        Originals.Remove(node);
    }

    private static bool IsBound(DependencyObject node, DependencyProperty property) =>
        BindingOperations.GetBindingExpressionBase(node, property) is not null;

    private static string Original(DependencyObject node, string current)
    {
        if (Originals.TryGetValue(node, out var cached) &&
            (current == cached || current == T(cached)))
        {
            return cached;
        }

        Originals.Remove(node);
        Originals.Add(node, current);
        return current;
    }

    private static void Walk(DependencyObject node, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node)) return;

        switch (node)
        {
            case Window w when !string.IsNullOrEmpty(w.Title) && !IsBound(w, Window.TitleProperty):
                w.Title = T(Original(w, w.Title));
                break;
            case TextBlock tb when !string.IsNullOrEmpty(tb.Text) && !IsBound(tb, TextBlock.TextProperty):
                tb.Text = T(Original(tb, tb.Text));
                break;
            case ContentControl cc when cc.Content is string content && content.Length > 0
                                        && !IsBound(cc, ContentControl.ContentProperty):
                cc.Content = T(Original(cc, content));
                break;
            case HeaderedContentControl hcc when hcc.Header is string header
                                                && !IsBound(hcc, HeaderedContentControl.HeaderProperty):
                hcc.Header = T(Original(hcc, header));
                break;
            case MenuItem mi when mi.Header is string header
                                && !IsBound(mi, HeaderedItemsControl.HeaderProperty):
                mi.Header = T(Original(mi, header));
                break;
        }

        if (node is FrameworkElement fe)
        {
            if (fe.ToolTip is string tip && !IsBound(fe, FrameworkElement.ToolTipProperty))
                fe.ToolTip = T(Original(fe, tip));
            if (fe.ContextMenu is not null) Walk(fe.ContextMenu, visited);
        }

        if (node is ItemsControl items)
        {
            foreach (var item in items.Items)
            {
                if (item is DependencyObject dobj) Walk(dobj, visited);
                else if (item is string str) { /* items source strings handled by content presenter */ }
            }
        }

        var count = 0;
        try { count = VisualTreeHelper.GetChildrenCount(node); } catch { }
        for (var i = 0; i < count; i++)
            Walk(VisualTreeHelper.GetChild(node, i), visited);

        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject dobj) Walk(dobj, visited);
    }
}
