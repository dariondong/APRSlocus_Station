using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class MapPage : UserControl
{
    private readonly DispatcherTimer _pushTimer;
    private MainViewModel? _vm;
    private IMapView? _map;
    private string _engine = "";
    private bool _ready;
    private bool _subscribed;
    private int _tick;

    public MapPage()
    {
        InitializeComponent();
        _pushTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1100) };
        _pushTimer.Tick += (_, _) => PushTick();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm = DataContext as MainViewModel;
        if (_vm is null) return;

        if (!_subscribed)
        {
            _subscribed = true;
            _vm.MapInvalidated += PushStations;
            _vm.SelectedStationChanged += OnSelectedStationChanged;
            _vm.MyPositionChanged += OnMyPositionChanged;
            _vm.CenterMapRequested += OnCenterMapRequested;
            _vm.MapSettingsChanged += OnMapSettingsChanged;
        }

        EnsureMap();
        var settings = _vm.Settings;
        var lat = settings.MapLatitude ?? _vm.ReferenceLatitude ?? 34.0;
        var lon = settings.MapLongitude ?? _vm.ReferenceLongitude ?? 105.0;
        var zoom = settings.MapZoom ?? (_vm.HasMyPosition ? 9 : 4);
        _map!.InitializeMap(_vm.MapStyle, _vm.MapDatum, lat, lon, zoom,
            _vm.Clustering, _vm.ShowLabels, settings.FilterRadiusKm, settings.Theme);
        _pushTimer.Start();
        PushAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _map?.SetVisible(false);
        _pushTimer.Stop();
        if (_vm is null) return;
        _vm.MapInvalidated -= PushStations;
        _vm.SelectedStationChanged -= OnSelectedStationChanged;
        _vm.MyPositionChanged -= OnMyPositionChanged;
        _vm.CenterMapRequested -= OnCenterMapRequested;
        _vm.MapSettingsChanged -= OnMapSettingsChanged;
        _subscribed = false;
    }

    private void EnsureMap()
    {
        if (_vm is null) return;
        var engine = string.Equals(_vm.Settings.MapEngine, "native", StringComparison.OrdinalIgnoreCase)
            ? "native" : "webview";
        if (_map is not null && _engine == engine)
        {
            _map.SetVisible(true);
            return;
        }

        DetachMap();
        _ready = false;
        _engine = engine;
        _map = engine == "native" ? new MapsuiMapView() : new MapView();
        MapHost.Content = _map;
        AttachMap(_map);
        _map.SetVisible(true);
    }

    private void AttachMap(IMapView map)
    {
        map.MapReady += OnMapReady;
        map.StationSelected += OnMapStationSelected;
        map.MapMoved += OnMapMoved;
        map.MapClicked += OnMapClicked;
        map.SetMyPositionRequested += OnSetMyPosition;
        map.CopyRequested += OnCopy;
        map.FavoriteToggled += OnFavorite;
        map.MessageRequested += OnMessage;
        map.CommandRequested += OnCommand;
        map.ViewOptionsChanged += OnViewOptions;
    }

    private void DetachMap()
    {
        if (_map is null) return;
        _map.MapReady -= OnMapReady;
        _map.StationSelected -= OnMapStationSelected;
        _map.MapMoved -= OnMapMoved;
        _map.MapClicked -= OnMapClicked;
        _map.SetMyPositionRequested -= OnSetMyPosition;
        _map.CopyRequested -= OnCopy;
        _map.FavoriteToggled -= OnFavorite;
        _map.MessageRequested -= OnMessage;
        _map.CommandRequested -= OnCommand;
        _map.ViewOptionsChanged -= OnViewOptions;
        _map.SetVisible(false);
        _map = null;
    }

    private void OnMapReady()
    {
        _ready = true;
        PushAll();
    }

    private void PushTick()
    {
        _tick++;
        if (!_ready) return;
        PushStations();
        if (_tick % 2 == 0) PushTrack();
        if (_tick % 2 == 1) PushMyPosition();
    }

    private void PushAll()
    {
        if (!_ready) return;
        PushStations();
        PushTrack();
        PushMyPosition();
    }

    private void PushStations()
    {
        if (!_ready || _vm is null || _map is null) return;
        _map.SendStations(_vm.BuildStationPayload());
    }

    private void PushTrack()
    {
        if (!_ready || _vm is null || _map is null) return;
        _map.SendTrack(_vm.BuildTrackPayload());
    }

    private void PushMyPosition()
    {
        if (!_ready || _vm is null || _map is null) return;
        _map.SendMyPosition(_vm.ReferenceLatitude, _vm.ReferenceLongitude, _vm.Settings.FilterRadiusKm);
    }

    private void OnSelectedStationChanged()
    {
        if (_vm is null || _map is null) return;
        _map.Select(_vm.SelectedStation?.Call);
        PushTrack();
    }

    private void OnMyPositionChanged() => PushMyPosition();

    private void OnCenterMapRequested(double lat, double lon, int zoom) => _map?.FlyTo(lat, lon, zoom);

    private void OnMapSettingsChanged()
    {
        if (_vm is null) return;
        var wasEngine = _engine;
        EnsureMap();
        if (_map is null) return;

        if (wasEngine != _engine)
        {
            var settings = _vm.Settings;
            var lat = settings.MapLatitude ?? _vm.ReferenceLatitude ?? 34.0;
            var lon = settings.MapLongitude ?? _vm.ReferenceLongitude ?? 105.0;
            var zoom = settings.MapZoom ?? (_vm.HasMyPosition ? 9 : 4);
            _map.InitializeMap(_vm.MapStyle, _vm.MapDatum, lat, lon, zoom,
                _vm.Clustering, _vm.ShowLabels, settings.FilterRadiusKm, settings.Theme);
            _ready = true;
        }
        else
        {
            _map.SetStyle(_vm.MapStyle, _vm.MapDatum);
            _map.SetOptions(_vm.Clustering, _vm.ShowLabels, _vm.Settings.FilterRadiusKm);
        }
        PushAll();
    }

    private void OnMapStationSelected(string call) => _vm?.SelectStationByCall(call);

    private void OnMapMoved(double lat, double lon, int zoom)
    {
        if (_vm is null) return;
        _vm.Settings.MapLatitude = lat;
        _vm.Settings.MapLongitude = lon;
        _vm.Settings.MapZoom = zoom;
    }

    private void OnMapClicked(double lat, double lon) { }

    private void OnSetMyPosition(double lat, double lon) => _vm?.SetMyPositionFromMap(lat, lon);

    private void OnCopy(string text)
    {
        try { Clipboard.SetText(text); _vm?.Notify("已复制"); } catch { }
    }

    private void OnFavorite(string call) => _vm?.ToggleFavoriteByCall(call);

    private void OnMessage(string call) => _vm?.OpenChatWith(call);

    private void OnCommand(string name, string? call)
    {
        if (_vm is null) return;
        switch (name)
        {
            case "aprsfi" when !string.IsNullOrEmpty(call):
                _vm.OpenAprsFiFor(call);
                break;
            case "mystation" when !string.IsNullOrEmpty(call):
                _vm.UseStationAsMyPosition(call);
                break;
            case "settings":
                _vm.Notify("请到设置页修改参数");
                break;
        }
    }

    private void OnViewOptions(string style, bool clustering, bool labels)
    {
        if (_vm is null) return;
        _vm.Settings.MapStyle = style;
        _vm.Settings.MapClustering = clustering;
        _vm.Settings.MapShowLabels = labels;
    }
}
