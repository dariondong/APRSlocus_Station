using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace APRSlocusStation.Views;

public partial class MapView : UserControl, IMapView
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _tileLimiter = new(8);
    private readonly string _tileCacheDir;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _environment;
    private bool _mapInitialized;
    private bool _helloReceived;
    private object? _pendingInit;

    public MapView()
    {
        InitializeComponent();
        _tileCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "APRSlocusStation", "tiles");
        Directory.CreateDirectory(_tileCacheDir);
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("APRSlocusStation/1.0 (+https://aprslocus.theez.top)");
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public event Action? MapReady;
    public event Action<string>? StationSelected;
    public event Action<double, double>? MapClicked;
    public event Action<double, double>? SetMyPositionRequested;
    public event Action<string>? CopyRequested;
    public event Action<double, double, int>? MapMoved;
    public event Action<string>? FavoriteToggled;
    public event Action<string>? MessageRequested;
    public event Action<string, string?>? CommandRequested;
    public event Action<string, bool, bool>? ViewOptionsChanged;

    public bool IsReady => _mapInitialized;

    public void SetVisible(bool visible)
    {
        Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Web.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_core is not null) return;
        try
        {
            LoadingDetail.Text = "初始化 WebView2…";
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "APRSlocusStation", "webview2");
            Directory.CreateDirectory(dataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir).ConfigureAwait(true);
            _environment = env;
            await Web.EnsureCoreWebView2Async(env).ConfigureAwait(true);
            _core = Web.CoreWebView2;

            var webDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Web");
            if (!File.Exists(Path.Combine(webDir, "index.html")))
            {
                ShowError("找不到地图资源目录：\n" + webDir);
                return;
            }
            _core.SetVirtualHostNameToFolderMapping("app.local", webDir,
                CoreWebView2HostResourceAccessKind.Allow);
            _core.Settings.AreDevToolsEnabled = false;
            _core.Settings.IsStatusBarEnabled = false;
            _core.Settings.AreDefaultContextMenusEnabled = false;
            _core.Settings.IsZoomControlEnabled = false;
            _core.WebMessageReceived += OnWebMessageReceived;
            _core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            _core.WebResourceRequested += OnWebResourceRequested;
            _core.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    ShowError("地图页面加载失败：" + args.WebErrorStatus);
            };
            LoadingDetail.Text = "加载 MapLibre…";
            _core.Navigate("https://app.local/index.html");
        }
        catch (Exception ex)
        {
            ShowError("WebView2 初始化失败：\n" + ex.Message +
                      "\n\n请确认已安装 Microsoft Edge WebView2 Runtime。");
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_core is not null)
            {
                _core.WebMessageReceived -= OnWebMessageReceived;
                _core.WebResourceRequested -= OnWebResourceRequested;
            }
        }
        catch { }
    }

    private void ShowError(string message)
    {
        ErrorPanel.Visibility = Visibility.Visible;
        ErrorText.Text = message;
        LoadingPanel.Visibility = Visibility.Collapsed;
    }

    private async void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = e.Request.Uri;
        if (!IsTileUrl(uri) || _core is null) return;

        var deferral = e.GetDeferral();
        await _tileLimiter.WaitAsync().ConfigureAwait(false);
        try
        {
            var cachePath = Path.Combine(_tileCacheDir, CacheName(uri));
            if (File.Exists(cachePath))
            {
                var bytes = await File.ReadAllBytesAsync(cachePath).ConfigureAwait(false);
                Serve(e, bytes);
                return;
            }
            try
            {
                var data = await _http.GetByteArrayAsync(uri).ConfigureAwait(false);
                if (data.Length > 0)
                {
                    try { await File.WriteAllBytesAsync(cachePath, data).ConfigureAwait(false); } catch { }
                    Serve(e, data);
                }
            }
            catch
            {
                // 网络不可用时交给 WebView2 默认处理（显示为缺块），不阻塞地图
            }
        }
        finally
        {
            _tileLimiter.Release();
            deferral.Complete();
        }
    }

    private void Serve(CoreWebView2WebResourceRequestedEventArgs e, byte[] bytes)
    {
        if (_environment is null) return;
        var stream = new MemoryStream(bytes, writable: false);
        var contentType = bytes.Length > 0 && bytes[0] == 0x89 ? "image/png" : "image/jpeg";
        e.Response = _environment.CreateWebResourceResponse(stream, 200, "OK",
            "Content-Type: " + contentType + "\r\nCache-Control: max-age=604800\r\nAccess-Control-Allow-Origin: *");
    }

    private static bool IsTileUrl(string uri)
    {
        if (!uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
        return uri.Contains("tile.openstreetmap.org", StringComparison.OrdinalIgnoreCase) ||
               uri.Contains("basemaps.cartocdn.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Contains("arcgisonline.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Contains("is.autonavi.com", StringComparison.OrdinalIgnoreCase);
    }

    private static string CacheName(string uri)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri))).ToLowerInvariant();
        return hash + (uri.Contains(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".img");
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (Environment.GetEnvironmentVariable("APRSLOCUS_DEBUG") == "1")
        {
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APRSlocusStation");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "web.log"),
                    $"[{DateTime.Now:HH:mm:ss.fff}] {e.WebMessageAsJson}\r\n");
            }
            catch { }
        }
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            switch (type)
            {
                case "hello":
                    _helloReceived = true;
                    TrySendInit();
                    break;
                case "ready":
                    LoadingPanel.Visibility = Visibility.Collapsed;
                    MapReady?.Invoke();
                    break;
                case "jserror":
                    try
                    {
                        var dir = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APRSlocusStation");
                        Directory.CreateDirectory(dir);
                        File.AppendAllText(Path.Combine(dir, "web.log"),
                            $"[{DateTime.Now:O}] {root.GetProperty("message").GetString()}\r\n");
                    }
                    catch { }
                    break;

                case "select":
                    if (root.TryGetProperty("call", out var call))
                        StationSelected?.Invoke(call.GetString() ?? "");
                    break;
                case "mapclick":
                    MapClicked?.Invoke(root.GetProperty("lat").GetDouble(), root.GetProperty("lng").GetDouble());
                    break;
                case "setmy":
                    SetMyPositionRequested?.Invoke(
                        root.GetProperty("lat").GetDouble(), root.GetProperty("lng").GetDouble());
                    break;
                case "copy":
                    if (root.TryGetProperty("text", out var text))
                        CopyRequested?.Invoke(text.GetString() ?? "");
                    break;
                case "favorite":
                    if (root.TryGetProperty("call", out var fav))
                        FavoriteToggled?.Invoke(fav.GetString() ?? "");
                    break;
                case "message":
                    if (root.TryGetProperty("call", out var msgCall))
                        MessageRequested?.Invoke(msgCall.GetString() ?? "");
                    break;
                case "command":
                    CommandRequested?.Invoke(
                        root.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                        root.TryGetProperty("call", out var c) ? c.GetString() : null);
                    break;
                case "options":
                    ViewOptionsChanged?.Invoke(
                        root.TryGetProperty("style", out var st) ? st.GetString() ?? "dark" : "dark",
                        !root.TryGetProperty("clustering", out var cl) || cl.GetBoolean(),
                        !root.TryGetProperty("labels", out var lb) || lb.GetBoolean());
                    break;
                case "move":
                    MapMoved?.Invoke(
                        root.GetProperty("lat").GetDouble(),
                        root.GetProperty("lng").GetDouble(),
                        root.GetProperty("zoom").GetInt32());
                    break;
            }
        }
        catch
        {
            // 忽略无法解析的消息
        }
    }

    /// <summary>发送初始化（只生效一次）。</summary>
    public void InitializeMap(string style, string datum, double lat, double lon, int zoom,
        bool clustering, bool labels, int radiusKm, string theme = "dark")
    {
        _mapInitialized = true;
        _pendingInit = new
        {
            type = "init",
            style,
            datum,
            lat,
            lon,
            zoom,
            clustering,
            labels,
            radius = radiusKm,
            theme,
            language = Localization.Loc.Language
        };
        TrySendInit();
    }

    private void TrySendInit()
    {
        if (_core is null || !_helloReceived || _pendingInit is null) return;
        try
        {
            var json = JsonSerializer.Serialize(_pendingInit);
            _core.PostWebMessageAsJson(json);
            _pendingInit = null;
        }
        catch { }
    }

    public void SendStations(string json)
    {
        if (_core is null) return;
        _core.PostWebMessageAsJson(json);
    }

    public void SendTrack(string json)
    {
        if (_core is null) return;
        _core.PostWebMessageAsJson(json);
    }

    public void SendMyPosition(double? lat, double? lon, int radiusKm)
    {
        if (_core is null) return;
        Send(new { type = "mypos", lat, lon, radius = radiusKm });
    }

    public void Select(string? call)
    {
        if (_core is null) return;
        Send(new { type = "select", call });
    }

    public void FlyTo(double lat, double lon, int zoom)
    {
        if (_core is null) return;
        Send(new { type = "fly", lat, lon, zoom });
    }

    public void SetStyle(string style, string datum)
    {
        if (_core is null) return;
        Send(new { type = "style", style, datum });
    }

    public void SetOptions(bool clustering, bool labels, int radiusKm)
    {
        if (_core is null) return;
        Send(new { type = "options", clustering, labels, radius = radiusKm });
    }

    public void Zoom(string direction)
    {
        if (_core is null) return;
        Send(new { type = "zoom", dir = direction });
    }

    private void Send(object payload)
    {
        if (_core is null) return;
        try { _core.PostWebMessageAsJson(JsonSerializer.Serialize(payload)); } catch { }
    }
}
