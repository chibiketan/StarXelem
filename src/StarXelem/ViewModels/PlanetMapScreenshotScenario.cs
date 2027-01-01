using System.Globalization;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using StarXelem.Models;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Position;

namespace StarXelem.ViewModels;

/// <summary>Met l'écran carte dans l'état demandé par les options <c>--map-…</c> de <see cref="AppConfig"/>, avant une capture d'écran.</summary>
public sealed class PlanetMapScreenshotScenario
{
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(120);

    private readonly IPlayerPositionService _position;
    private readonly INetworkTimeService _time;
    private readonly ILogger<PlanetMapScreenshotScenario> _logger;

    public PlanetMapScreenshotScenario(IPlayerPositionService position, INetworkTimeService time, ILogger<PlanetMapScreenshotScenario> logger)
    {
        _position = position;
        _time = time;
        _logger = logger;
    }

    /// <summary>Attend la planète entière, puis applique les options une par une. Le p4k doit être chargé.</summary>
    public async Task RunAsync(PlanetMapTabViewModel map)
    {
        var limit = DateTime.UtcNow + LoadTimeout;
        while (!map.IsReadyForScreenshot && DateTime.UtcNow < limit)
        {
            await Task.Delay(250).ConfigureAwait(false);
        }
        if (AppConfig.MapView is { } view)
        {
            await Dispatcher.UIThread.InvokeAsync(() => map.CenterRequest = new PlanetMapCenterRequest(view.Latitude, view.Longitude, view.WidthKm * 1000));
            // les tuiles se calculent en arrière-plan (ou se relisent dans le cache)
            await Task.Delay(15000).ConfigureAwait(false);
        }
        if (AppConfig.MapLayers.Count > 0)
        {
            await Dispatcher.UIThread.InvokeAsync(() => CheckLayers(map, AppConfig.MapLayers));
            await Task.Delay(3000).ConfigureAwait(false);
        }
        if (AppConfig.MapTerrain.Count > 0)
        {
            await Dispatcher.UIThread.InvokeAsync(() => map.Terrain.Apply(AppConfig.MapTerrain));
            // la vue de 200 km est la plus longue à calculer
            await Task.Delay(8000).ConfigureAwait(false);
        }
        if (AppConfig.MapSelect)
        {
            await Dispatcher.UIThread.InvokeAsync(() => SelectClusterNearCenter(map));
            await Task.Delay(1000).ConfigureAwait(false);
        }
        if (AppConfig.MapPlayer is { } player)
        {
            await Dispatcher.UIThread.InvokeAsync(() => SimulatePlayer(map.Session.Radius, player));
        }
        if (AppConfig.MapOverlay)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                map.Selection.ToggleTargetCommand.Execute(null);
                map.ToggleOverlayCommand.Execute(null);
            });
        }
        await Task.Delay(500).ConfigureAwait(false);
    }

    /// <summary>Coche les minerais donnés dans « Couches ».</summary>
    private static void CheckLayers(PlanetMapTabViewModel map, IReadOnlySet<string> keys)
    {
        foreach (var item in map.Layers.Items.Where(i => keys.Contains(i.Key)))
        {
            item.IsChecked = true;
        }
    }

    /// <summary>Ouvre la fiche de l'amas affiché le plus proche du centre demandé.</summary>
    private static void SelectClusterNearCenter(PlanetMapTabViewModel map)
    {
        if (map.CenterRequest is not { } center || map.Layers.Marks.Count == 0)
        {
            return;
        }
        var c = PlanetMapView.ToVector(center.Latitude, center.Longitude);
        map.OnMapItemClicked(map.Layers.Marks.MaxBy(m => m.Point.Dot(c)));
    }

    /// <summary>Passe au service une copie <c>/showlocation</c> fabriquée, sans toucher au presse-papiers.</summary>
    private void SimulatePlayer(double radius, MapPlayerOption player)
    {
        if (_position.Frame is not { } frame)
        {
            _logger.LogWarning("Position simulée ignorée : le repère de la planète n'est pas chargé");
            return;
        }
        var direction = PlanetMapView.ToVector(player.Latitude, player.Longitude);
        var r = radius + player.Altitude;
        var pcUtc = DateTime.UtcNow.AddSeconds(-player.AgeSeconds);
        var root = frame.ToRoot(r * direction.X, r * direction.Y, r * direction.Z, _time.Correct(pcUtc));
        _position.Process(string.Create(CultureInfo.InvariantCulture, $"Coordinates: x:{root.X:F6} y:{root.Y:F6} z:{root.Z:F6}"), pcUtc);
    }
}
