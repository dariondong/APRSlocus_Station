namespace APRSlocusStation.Views;

/// <summary>地图渲染引擎的统一接口：WebView2/MapLibre 或原生 GMap.NET。</summary>
public interface IMapView
{
    event Action? MapReady;
    event Action<string>? StationSelected;
    event Action<double, double, int>? MapMoved;
    event Action<double, double>? MapClicked;
    event Action<double, double>? SetMyPositionRequested;
    event Action<string>? CopyRequested;
    event Action<string>? FavoriteToggled;
    event Action<string>? MessageRequested;
    event Action<string, string?>? CommandRequested;
    event Action<string, bool, bool>? ViewOptionsChanged;

    void InitializeMap(string style, string datum, double lat, double lon, int zoom,
        bool clustering, bool labels, int radiusKm, string theme = "dark");
    void SetVisible(bool visible);
    void SendStations(string json);
    void SendTrack(string json);
    void SendMyPosition(double? lat, double? lon, int radiusKm);
    void Select(string? call);
    void FlyTo(double lat, double lon, int zoom);
    void SetStyle(string style, string datum);
    void SetOptions(bool clustering, bool labels, int radiusKm);
}
