using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using StarXelem.Services;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Rochers un par un des amas vus de près.</summary>
public sealed partial class PlanetMapRocksViewModel : ObservableObject
{
    /// <summary>Au-delà, les rochers des vues précédentes sont oubliés.</summary>
    private const int MaxDetailedClusters = 20_000;

    private readonly ILogger _logger;
    private PlanetMapData? _data;
    private RetryableLazy<PlanetRockDetails>? _details;

    /// <summary>Rochers de l'amas de la fiche, qui peut ne pas être vu de près sur la carte.</summary>
    private (PlanetMapCellKey Key, IReadOnlyList<PlanetMapRock> Rocks)? _card;

    public PlanetMapRocksViewModel(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Rochers des amas vus de près ; null tant qu'aucun n'a été demandé.</summary>
    [ObservableProperty]
    private IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>? _rocks;

    /// <summary>Données de la planète affichée ; les rochers déjà calculés avec d'autres données ne valent plus.</summary>
    public void SetData(PlanetMapData? data)
    {
        Rocks = null;
        if (_data == data)
        {
            return;
        }
        _data = data;
        _card = null;
        _details = data is null ? null : new RetryableLazy<PlanetRockDetails>(() => Task.Run(() => new PlanetRockDetails(data.Terrain, data.Catalog)));
    }

    /// <summary>Rochers déjà calculés de l'amas ; null s'il faut d'abord appeler <see cref="LoadAsync"/>, liste vide s'ils ne sont pas calculables.</summary>
    public IReadOnlyList<PlanetMapRock>? Find(PlanetMapCluster cluster)
    {
        var key = PlanetMapCellKey.Of(cluster);
        return Rocks?.GetValueOrDefault(key) ?? (_card is { } card && card.Key == key ? card.Rocks : null);
    }

    /// <summary>Calcule en tâche de fond les rochers de l'amas de la fiche, sans rien changer à la carte.</summary>
    /// <returns>Vrai si <see cref="Find"/> les donne maintenant ; faux si les données du jeu ne sont pas lues.</returns>
    public async Task<bool> LoadAsync(PlanetMapCluster cluster)
    {
        // les données peuvent changer pendant le calcul (autre version du jeu) : on recommence avec les nouvelles
        while (_data is { } data && _details is { } lazy)
        {
            var key = PlanetMapCellKey.Of(cluster);
            IReadOnlyList<PlanetMapRock> rocks = [];
            try
            {
                var details = await lazy.GetAsync();
                rocks = (await Task.Run(() => details.Compute([cluster])))[key];
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Calcul des rochers de l'amas impossible");
            }
            if (_data == data)
            {
                _card = (key, rocks);
                return true;
            }
        }
        return false;
    }

    /// <summary>Calcule en tâche de fond les rochers des amas que la carte montre de près.</summary>
    /// <returns>Faux si le calcul a échoué ou ne vaut plus (autre version du jeu) : la carte pourra le redemander.</returns>
    public async Task<bool> ShowAsync(IReadOnlyList<PlanetMapCluster> clusters)
    {
        if (_data is not { } data || _details is not { } lazy)
        {
            return false;
        }
        try
        {
            var details = await lazy.GetAsync();
            var found = await Task.Run(() => details.Compute(clusters));
            if (_data != data)
            {
                return false;
            }
            if (Rocks is { } old && old.Count + found.Count > MaxDetailedClusters)
            {
                // efface aussi les demandes déjà faites par la carte
                Rocks = null;
            }
            var merged = Rocks is null ? new Dictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>() : new Dictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>(Rocks);
            foreach (var (key, rocks) in found)
            {
                merged[key] = rocks;
            }
            Rocks = merged;
            return true;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Calcul des rochers de la vue impossible");
            return false;
        }
    }
}
