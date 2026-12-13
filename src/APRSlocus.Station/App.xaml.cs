using System.IO;
using System.Windows;
using System.Windows.Threading;
using APRSlocus.Core.Settings;
using APRSlocusStation.Localization;
using APRSlocusStation.Services;

namespace APRSlocusStation;

public partial class App : Application
{
    public static ViewModels.MainViewModel? MainViewModel { get; private set; }
    public static Services.AppServices? Services { get; private set; }
    private static readonly string LifeLog = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APRSlocusStation", "life.log");

    private static void Life(string message)
    {
        if (Environment.GetEnvironmentVariable("APRSLOCUS_DEBUG") != "1") return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LifeLog)!);
            File.AppendAllText(LifeLog, $"[{DateTime.Now:O}] {message}\r\n");
        }
        catch { }
    }

    private Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        Life("OnStartup");
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Life("UNHANDLED: " + args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Life("TASK: " + args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Life("ProcessExit");
        _mutex = new Mutex(true, "APRSlocusStation.SingleInstance", out var isNew);
        if (!isNew)
        {
            Life("Already running -> shutdown");
            MessageBox.Show("APRSlocus Station 已经在运行。", "APRSlocus Station",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APRSlocusStation");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"),
                    $"[{DateTime.Now:O}] {args.Exception}\r\n");
            }
            catch { }
            args.Handled = true;
        };

        Services = new Services.AppServices();
        Services.Initialize();
        Loc.Language = Services.Settings.Language;
        ThemeManager.Apply(Services.Settings.Theme);
        MainViewModel = new ViewModels.MainViewModel(Services);
        MainViewModel.Start();

        Window startup = Services.Settings.OobeDone
            ? new MainWindow()
            : new OnboardingWindow();
        Current.MainWindow = startup;
        startup.Show();
    }

    /// <summary>重新打开首次设置向导。</summary>
    public void ShowOnboarding()
    {
        var old = MainWindow;
        var wizard = new OnboardingWindow
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        Current.MainWindow = wizard;
        wizard.Show();
        old?.Close();
    }

    /// <summary>首次向导中实时预览主题 / 语言：携带当前输入重建向导窗口。</summary>
    public void PreviewOnboarding(AppSettings draft, int step)
    {
        ThemeManager.Apply(draft.Theme);
        Loc.Language = draft.Language;

        var old = MainWindow;
        var wizard = new OnboardingWindow(draft, step)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        Current.MainWindow = wizard;
        wizard.Show();
        old?.Close();
    }

    /// <summary>切换主题并重建主窗口（保留当前会话与数据）。</summary>
    public void SwitchTheme(string theme)
    {
        if (Services is not null)
        {
            Services.Settings.Theme = theme;
            Services.SaveSettings();
        }
        RebuildShell();
    }

    public void SwitchLanguage(string language)
    {
        if (Services is not null)
        {
            Services.Settings.Language = language;
            Services.SaveSettings();
        }
        Loc.Language = language;
        RebuildShell();
    }

    private void RebuildShell()
    {
        if (Services is null) return;
        ThemeManager.Apply(Services.Settings.Theme);
        Loc.Language = Services.Settings.Language;
        MainViewModel?.RefreshLanguage();

        var old = MainWindow;
        var win = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = old?.Left ?? 100,
            Top = old?.Top ?? 100,
            Width = old?.Width ?? 1480,
            Height = old?.Height ?? 920
        };
        Current.MainWindow = win;
        win.Show();
        if (old is not null)
        {
            if (old.WindowState == WindowState.Maximized) win.WindowState = WindowState.Maximized;
            old.Close();
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        Life("OnExit code=" + e.ApplicationExitCode);
        try { MainViewModel?.Shutdown(); } catch { }
        try { Services?.Dispose(); } catch { }
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
