using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using StarXelem.Services;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Rochers un par un de près, et arrivée depuis l'écran Minage (« Voir sur la carte »).</summary>
public partial class PlanetMapTabViewModel
{
    /// <summary>Au-delà, les rochers des vues précédentes sont oubliés.</summary>
    private const int MaxDetailedClusters = 20_000;

    private (PlanetMapData Data, RetryableLazy<PlanetRockDetails> Details)? _details;

    /// <summary>Rochers des amas vus de près ; null tant qu'aucun n'a été demandé.</summary>
    [ObservableProperty]
    private IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>? _detailRocks;

    /// <summary>Autre version du jeu : les rochers déjà calculés ne valent plus.</summary>
    partial void OnTilesChanged(PlanetMapTiles? value) => DetailRocks = null;

    /// <summary>Calcule en tâche de fond les rochers des amas que la carte montre de près.</summary>
    /// <returns>Faux si le calcul a échoué ou ne vaut plus (autre version du jeu) : la carte pourra le redemander.</returns>
    public async Task<bool> ShowRocksAsync(IReadOnlyList<PlanetMapCluster> clusters)
    {
        if (Tiles?.Data is not { } data)
        {
            return false;
        }
        try
        {
            if (_details?.Data != data)
            {
                _details = (data, new RetryableLazy<PlanetRockDetails>(() => Task.Run(() => new PlanetRockDetails(data.Terrain, data.Catalog))));
            }
            var details = await _details.Value.Details.GetAsync();
            var found = await Task.Run(() => details.Compute(clusters));
            if (Tiles?.Data != data)
            {
                return false;
            }
            if (DetailRocks is { } old && old.Count + found.Count > MaxDetailedClusters)
            {
                // efface aussi les demandes déjà faites par la carte
                DetailRocks = null;
            }
            var merged = DetailRocks is null ? new Dictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>() : new Dictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>(DetailRocks);
            foreach (var (key, rocks) in found)
            {
                merged[key] = rocks;
            }
            DetailRocks = merged;
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Calcul des rochers de la vue impossible");
            return false;
        }
    }

    /// <summary>Option <c>--map-player</c> : passe au service une copie <c>/showlocation</c> fabriquée, sans toucher au presse-papiers.</summary>
    public void SimulatePlayer(string text)
    {
        var v = text.Split(',').Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (v.Length != 4 || _position.Frame is not { } frame)
        {
            _logger.LogWarning("Position simulée ignorée : quatre nombres attendus, et le repère de la planète doit être chargé");
            return;
        }
        double lat = v[0] * Math.PI / 180, lon = v[1] * Math.PI / 180, r = Radius + v[2];
        var pcUtc = DateTime.UtcNow.AddSeconds(-v[3]);
        var root = frame.ToRoot(r * Math.Cos(lat) * Math.Cos(lon), r * Math.Cos(lat) * Math.Sin(lon), r * Math.Sin(lat), _ntp.Correct(pcUtc));
        _position.Process(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Coordinates: x:{root.X:F6} y:{root.Y:F6} z:{root.Z:F6}"), pcUtc);
    }

    /// <summary>« Voir sur la carte » de l'écran Minage : ce minerai seul, sur la planète entière ; les filtres sont gardés.</summary>
    public void ShowMineral(string key)
    {
        // lu par BuildLayers si le menu n'est pas encore construit (premier affichage de l'écran)
        _checkedMinerals.Clear();
        _checkedMinerals.Add(key);
        foreach (var item in LayerGroups.SelectMany(g => g.Items).ToList())
        {
            item.IsChecked = string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase);
        }
        IsLayersOpen = false;
        CenterRequest = PlanetMapCenterRequest.WholePlanet();
    }
}
