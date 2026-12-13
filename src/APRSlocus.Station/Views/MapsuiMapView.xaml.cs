using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using BruTile.Predefined;
using BruTile.Web;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Tiling;
using Mapsui.Tiling.Layers;
using APRSlocus.Core.Geo;

namespace APRSlocusStation.Views;

/// <summary>原生 WPF/Skia 地图（Mapsui + OpenStreetMap 瓦片），不依赖 WebView2。</summary>
public partial class MapsuiMapView : UserControl, IMapView
{
    private readonly Map _map = new();
    private TileLayer? _tileLayer;
    private readonly MemoryLayer _stationLayer = new("stations") { Style = null };
    private readonly MemoryLayer _positionLayer = new("position") { Style = null };
    private readonly List<MarkerData> _stations = new();
    private string? _selected;
    private bool _labels = true;
    private bool _initialized;

    public MapsuiMapView()
    {
        InitializeComponent();
        _tileLayer = CreateTileLayer("dark");
        _map.Layers.Add(_tileLayer);
        _map.Layers.Add(_stationLayer);
        _map.Layers.Add(_positionLayer);
        MapControl.Map = _map;
        MapControl.MapTapped += (_, e) =>
        {
            try
            {
                var info = e.GetMapInfo(_map.Layers);
                if (info?.Feature is { } feature && feature["call"] is string call)
                    StationSelected?.Invoke(call);
            }
            catch { }
        };
        Loaded += (_, _) => { try { MapControl.ForceUpdate(); _map.Refresh(); } catch { } };
    }

    public event Action? MapReady;
    public event Action<string>? StationSelected;
    public event Action<double, double, int>? MapMoved;
    public event Action<double, double>? MapClicked;
    public event Action<double, double>? SetMyPositionRequested;
    public event Action<string>? CopyRequested;
    public event Action<string>? FavoriteToggled;
    public event Action<string>? MessageRequested;
    public event Action<string, string?>? CommandRequested;
    public event Action<string, bool, bool>? ViewOptionsChanged;

    public void InitializeMap(string style, string datum, double lat, double lon, int zoom,
        bool clustering, bool labels, int radiusKm, string theme = "dark")
    {
        _labels = labels;
        SetStyle(style, datum);
        var point = Project(lat, lon);
        var z = Math.Clamp(zoom, 2, 18);
        if (z < _map.Navigator.Resolutions.Count)
            _map.Navigator.CenterOnAndZoomTo(point, _map.Navigator.Resolutions[z]);
        else
            _map.Navigator.CenterOn(point);

        if (_initialized) return;
        _initialized = true;
        try { MapControl.ForceUpdate(); } catch { }
        MapReady?.Invoke();
    }

    public void SetVisible(bool visible) => Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public void SendStations(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items)) return;

            _stations.Clear();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 20) continue;
                _stations.Add(new MarkerData(
                    item[0].GetString() ?? "",
                    item[1].GetDouble(),
                    item[2].GetDouble(),
                    item[3].GetString() ?? "offline",
                    item[7].GetString() ?? ""));
            }
            RebuildStations();
        }
        catch
        {
            // 原生地图容错：单条坏数据不影响其他台站
        }
    }

    public void SendTrack(string json) { }

    public void SendMyPosition(double? lat, double? lon, int radiusKm)
    {
        if (lat is null || lon is null)
        {
            _positionLayer.Features = Array.Empty<IFeature>();
            _map.Refresh();
            return;
        }

        var point = Project(lat.Value, lon.Value);
        var feature = new PointFeature(point);
        feature.Styles.Add(new SymbolStyle
        {
            SymbolScale = 0.8,
            Fill = new Brush(Color.FromArgb(255, 59, 130, 246)),
            Outline = new Pen(Color.White, 2)
        });
        _positionLayer.Features = new IFeature[] { feature };
        _map.Refresh();
    }

    public void Select(string? call)
    {
        _selected = call;
        RebuildStations();
    }

    public void FlyTo(double lat, double lon, int zoom)
    {
        var point = Project(lat, lon);
        var z = Math.Clamp(zoom, 2, 18);
        if (z < _map.Navigator.Resolutions.Count)
            _map.Navigator.CenterOnAndZoomTo(point, _map.Navigator.Resolutions[z]);
        else
            _map.Navigator.CenterOn(point);
    }

    public void SetStyle(string style, string datum)
    {
        if (_tileLayer is null) return;
        var replacement = CreateTileLayer(style);
        _map.Layers.Remove(_tileLayer);
        _map.Layers.Insert(0, replacement);
        _tileLayer = replacement;
        _map.Refresh();
    }

    private static TileLayer CreateTileLayer(string style)
    {
        var url = "https://webst02.is.autonavi.com/appmaptile?style=6&x={x}&y={y}&z={z}";
        var source = new HttpTileSource(new GlobalSphericalMercator(0, 18), url, name: "AMap");
        return new TileLayer(source) { Name = "AMap" };
    }

    public void SetOptions(bool clustering, bool labels, int radiusKm)
    {
        if (_labels == labels) return;
        _labels = labels;
        RebuildStations();
    }

    private void RebuildStations()
    {
        var features = new List<IFeature>(_stations.Count);
        foreach (var station in _stations)
        {
            var point = Project(station.Lat, station.Lon);
            var feature = new PointFeature(point)
            {
                ["call"] = station.Call
            };
            var selected = station.Call.Equals(_selected, StringComparison.OrdinalIgnoreCase);
            feature.Styles.Add(new SymbolStyle
            {
                SymbolScale = selected ? 1.4 : 1.0,
                Fill = new Brush(StatusColor(station.Status)),
                Outline = new Pen(selected ? Color.FromArgb(255, 59, 130, 246) : Color.White, selected ? 2 : 1)
            });
            if (_labels || selected)
            {
                feature.Styles.Add(new LabelStyle
                {
                    Text = station.Call,
                    Font = new Font { Size = selected ? 12 : 9.5 },
                    ForeColor = Color.White,
                    Halo = new Pen(Color.FromArgb(230, 11, 18, 32), 3)
                });
            }
            features.Add(feature);
        }

        _stationLayer.Features = features;
        _map.Refresh();
    }

    private static MPoint Project(double lat, double lon)
    {
        var gcj = ChinaCoordinates.Wgs84ToGcj02(lat, lon);
        var p = SphericalMercator.FromLonLat(gcj.Longitude, gcj.Latitude);
        return new MPoint(p.x, p.y);
    }

    private static Color StatusColor(string status) => status switch
    {
        "online" => Color.FromArgb(255, 34, 197, 94),
        "moving" => Color.FromArgb(255, 245, 158, 11),
        "stopped" => Color.FromArgb(255, 148, 163, 184),
        "emergency" => Color.FromArgb(255, 239, 68, 68),
        _ => Color.FromArgb(255, 100, 116, 139)
    };

    private sealed record MarkerData(string Call, double Lat, double Lon, string Status, string Type);
}
