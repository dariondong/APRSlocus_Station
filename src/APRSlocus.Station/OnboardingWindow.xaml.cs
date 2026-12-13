using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Settings;
using APRSlocusStation.Localization;
using APRSlocusStation.Services;

namespace APRSlocusStation;

public partial class OnboardingWindow : Window
{
    private readonly Services.AppServices _services;
    private readonly AppSettings _baseSettings;
    private readonly int _initialStep;
    private int _step;
    private bool _loading;

    private static readonly string[] Titles =
    {
        "欢迎使用 APRSlocus Station",
        "你的电台身份",
        "你的位置",
        "连接 APRS-IS",
        "准备就绪"
    };

    private static readonly string[] Subtitles =
    {
        "几步完成呼号、位置与连接设置。",
        "呼号用于 APRS 报文；SSID 可选。",
        "用于地图上的“我的位置”，可以留空。",
        "服务器不预置，留空可先本地使用。",
        "确认信息后即可开始。"
    };

    public OnboardingWindow() : this(null, 0)
    {
    }

    public OnboardingWindow(AppSettings? draft, int step)
    {
        InitializeComponent();
        _services = App.Services ?? throw new InvalidOperationException("Services 未初始化");
        _baseSettings = draft ?? _services.Settings;
        _initialStep = Math.Clamp(step, 0, 4);
        Loaded += (_, _) =>
        {
            LoadFromSettings();
            ApplyStep(_initialStep);
            Loc.ApplyTo(this);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        };
        StateChanged += (_, _) => { };
    }

    private void LoadFromSettings()
    {
        var s = _baseSettings;
        _loading = true;
        var (call, ssid) = SplitCall(s.Callsign);
        CallBox.Text = call;
        for (var i = 0; i <= 15; i++) SsidBox.Items.Add(i);
        SsidBox.SelectedItem = ssid;
        CommentBox.Text = s.Comment;
        SymbolBox.SelectedIndex = s.Symbol switch
        {
            "-" => 1,
            "[" => 2,
            "#" => 3,
            "_" => 4,
            "=" => 5,
            _ => 0
        };
        LatBox.Text = s.MyLatitude?.ToString("F5") ?? "";
        LonBox.Text = s.MyLongitude?.ToString("F5") ?? "";
        AltBox.Text = s.MyAltitudeMeters?.ToString("F0") ?? "";
        HostBox.Text = s.AprsIsHost;
        PortBox.Text = s.AprsIsPort.ToString();
        TlsBox.IsChecked = s.AprsIsTls;
        AutoConnectBox.IsChecked = s.AprsIsAutoConnect;
        ThemeBox.SelectedIndex = s.Theme == "light" ? 1 : 0;
        LangBox.SelectedIndex = s.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        CallBox.TextChanged += (_, _) => RefreshPreview();
        SsidBox.SelectionChanged += (_, _) => RefreshPreview();
        RefreshPreview();
        _loading = false;
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        PreviewSelection();
    }

    private void Lang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        PreviewSelection();
    }

    private void PreviewSelection()
    {
        if (_loading) return;
        var draft = CaptureSettings(includeIdentity: true);
        // 在下一个调度周期重建向导，避免在 ComboBox 事件中关闭自身。
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (Application.Current is App app) app.PreviewOnboarding(draft, _step);
        }), DispatcherPriority.Background);
    }

    private AppSettings CaptureSettings(bool includeIdentity)
    {
        var s = _baseSettings.Clone();
        s.Theme = ThemeBox.SelectedIndex == 1 ? "light" : "dark";
        s.MapStyle = s.Theme == "light" ? "light" : "dark";
        s.Language = LangBox.SelectedIndex == 1 ? "en-US" : "zh-CN";
        if (!includeIdentity) return s;

        s.Callsign = FullCall();
        s.Comment = CommentBox.Text.Trim();
        if (SymbolBox.SelectedItem is ComboBoxItem item && item.Tag is string symbol)
            s.Symbol = symbol;
        s.MyLatitude = double.TryParse(LatBox.Text, out var lat) ? lat : null;
        s.MyLongitude = double.TryParse(LonBox.Text, out var lon) ? lon : null;
        s.MyAltitudeMeters = double.TryParse(AltBox.Text, out var alt) ? alt : null;
        s.AprsIsHost = HostBox.Text.Trim();
        s.AprsIsPort = int.TryParse(PortBox.Text, out var port) ? port : 14580;
        s.AprsIsTls = TlsBox.IsChecked == true;
        s.AprsIsAutoConnect = AutoConnectBox.IsChecked == true;
        s.AprsIsPasscode = string.IsNullOrWhiteSpace(s.Callsign) ? -1 : AprsPasscode.Compute(s.Callsign.Split('-')[0]);
        return s;
    }

    private static (string Call, int Ssid) SplitCall(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ("", 0);
        var i = raw.LastIndexOf('-');
        if (i > 0 && int.TryParse(raw[(i + 1)..], out var ssid))
            return (raw[..i].ToUpperInvariant(), Math.Clamp(ssid, 0, 15));
        return (raw.ToUpperInvariant(), 0);
    }

    private string FullCall()
    {
        var call = CallBox.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(call)) return "";
        var ssid = SsidBox.SelectedItem is int i ? i : 0;
        return ssid == 0 ? call : $"{call}-{ssid}";
    }

    private void RefreshPreview()
    {
        var full = FullCall();
        CallPreview.Text = string.IsNullOrEmpty(full) ? "未填写呼号" : full;
        SummaryCall.Text = CallPreview.Text;
        FinalCall.Text = CallPreview.Text;
    }

    private void ApplyStep(int step)
    {
        _step = Math.Clamp(step, 0, 4);
        Panel1.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        Panel2.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Panel3.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Panel4.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Panel5.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;

        HeaderTitle.Text = Titles[_step];
        HeaderSubtitle.Text = Subtitles[_step];
        BackButton.IsEnabled = _step > 0;
        NextButton.Content = _step == 4 ? "完成并启动" : "下一步";
        SkipButton.Content = _step == 4 ? "" : "跳过";
        SkipButton.Visibility = _step == 4 ? Visibility.Collapsed : Visibility.Visible;

        var dots = new[] { StepDot1, StepDot2, StepDot3, StepDot4, StepDot5 };
        var nums = new[] { StepNum1, StepNum2, StepNum3, StepNum4, StepNum5 };
        for (var i = 0; i < dots.Length; i++)
        {
            dots[i].Background = i == _step
                ? (System.Windows.Media.Brush)FindResource("Accent")
                : (System.Windows.Media.Brush)FindResource("Surface2");
            nums[i].Foreground = i == _step
                ? System.Windows.Media.Brushes.White
                : (System.Windows.Media.Brush)FindResource("Muted");
        }

        Loc.ApplyTo(this);
        var active = _step switch
        {
            0 => (FrameworkElement)Panel1,
            1 => Panel2,
            2 => Panel3,
            3 => Panel4,
            _ => (FrameworkElement)Panel5
        };
        AnimateIn(active, 12, 0);
        if (_step == 3) SummaryCall.Text = string.IsNullOrEmpty(FullCall()) ? "未填写" : FullCall();
        if (_step == 4) FillSummary();
    }

    private static void AnimateIn(FrameworkElement element, double offsetX, double offsetY)
    {
        element.Opacity = 0;
        var transform = new TranslateTransform(offsetX, offsetY);
        element.RenderTransform = transform;
        var duration = TimeSpan.FromMilliseconds(190);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
        transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offsetX, 0, duration));
        transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, duration));
    }

    private void FillSummary()
    {
        FinalCall.Text = string.IsNullOrEmpty(FullCall()) ? "未填写" : FullCall();
        var lat = LatBox.Text.Trim();
        var lon = LonBox.Text.Trim();
        FinalPos.Text = lat.Length > 0 && lon.Length > 0 ? $"{lat}, {lon}" : "未设置";
        FinalServer.Text = string.IsNullOrWhiteSpace(HostBox.Text)
            ? "未配置（仅本地）"
            : $"{HostBox.Text.Trim()}:{PortBox.Text.Trim()}";
        FinalTheme.Text = ThemeBox.SelectedIndex == 1 ? "白色" : "深色";
    }

    private bool ValidateStep()
    {
        if (_step == 1)
        {
            if (FullCall().Length < 3)
            {
                HeaderSubtitle.Text = "请填写至少 3 个字符的呼号。";
                HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Red");
                return false;
            }
            var baseCall = FullCall().Split('-')[0];
            if (!baseCall.All(char.IsLetterOrDigit))
            {
                HeaderSubtitle.Text = "呼号只能包含字母和数字。";
                HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Red");
                return false;
            }
        }
        else if (_step == 2)
        {
            if (LatBox.Text.Trim().Length > 0 && !double.TryParse(LatBox.Text, out _) ||
                LonBox.Text.Trim().Length > 0 && !double.TryParse(LonBox.Text, out _))
            {
                HeaderSubtitle.Text = "经纬度格式不正确，可以留空。";
                HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Red");
                return false;
            }
        }
        else if (_step == 3)
        {
            if (PortBox.Text.Trim().Length > 0 && !int.TryParse(PortBox.Text, out _))
            {
                HeaderSubtitle.Text = "端口必须是数字。";
                HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Red");
                return false;
            }
        }
        HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Muted");
        HeaderSubtitle.Text = Subtitles[_step];
        return true;
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateStep()) return;
        if (_step < 4)
        {
            ApplyStep(_step + 1);
            return;
        }
        Finish(skip: false);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => ApplyStep(_step - 1);

    private void Skip_Click(object sender, RoutedEventArgs e) => Finish(skip: true);

    private async void Finish(bool skip)
    {
        try
        {
            var s = _services.Settings;
            var draft = CaptureSettings(includeIdentity: !skip);
            s.Callsign = draft.Callsign;
            s.Comment = draft.Comment;
            s.Symbol = draft.Symbol;
            s.MyLatitude = draft.MyLatitude;
            s.MyLongitude = draft.MyLongitude;
            s.MyAltitudeMeters = draft.MyAltitudeMeters;
            s.AprsIsHost = draft.AprsIsHost;
            s.AprsIsPort = draft.AprsIsPort;
            s.AprsIsTls = draft.AprsIsTls;
            s.AprsIsAutoConnect = draft.AprsIsAutoConnect;
            s.AprsIsPasscode = draft.AprsIsPasscode;
            s.Theme = draft.Theme;
            s.MapStyle = draft.MapStyle;
            s.Language = draft.Language;
            s.OobeDone = true;
            _services.SettingsStore.Save(s);
            Loc.Language = s.Language;
            ThemeManager.Apply(s.Theme);
            await _services.ApplyAsync(s, restartLinks: true, restartAudio: false).ConfigureAwait(true);
            App.MainViewModel?.RefreshLanguage();

            var main = new MainWindow();
            Application.Current.MainWindow = main;
            main.Show();
            Close();
        }
        catch (Exception ex)
        {
            HeaderSubtitle.Text = "保存失败：" + ex.Message;
            HeaderSubtitle.Foreground = (System.Windows.Media.Brush)FindResource("Red");
        }
    }
}
