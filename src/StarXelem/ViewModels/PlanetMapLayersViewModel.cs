using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Menu « Couches » (minerais et lieux) et amas dessinés sur la carte.</summary>
public sealed partial class PlanetMapLayersViewModel : ObservableObject
{
    /// <summary>Minerai trouvé en jeu, mais dont des amas prévus étaient vides (défaut signalé au studio, STARC-227257) : bandeau d'avertissement.</summary>
    private const string UnreliableMineral = "sadaryx";

    /// <summary>Minerai qui demande de l'herbe, estimée d'après la pluie seulement : bandeau d'avertissement.</summary>
    private const string GrassMineral = "dolivine";

    private readonly PlanetMapSession _session;
    private readonly PlanetMapFiltersViewModel _filters;
    private readonly IPlanetMapStore _store;
    private readonly ILogger _logger;
    private readonly Dictionary<string, IReadOnlyList<PlanetMapCluster>> _clusters = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checkedMinerals = new(StringComparer.OrdinalIgnoreCase);
    private bool _refreshPosted;
    private int _refreshVersion;
    private int _shownCount;
    private int _visibleCount;

    public PlanetMapLayersViewModel(PlanetMapSession session, PlanetMapFiltersViewModel filters, PlanetMapComputeViewModel compute, IPlanetMapStore store, ILogger logger)
    {
        _session = session;
        _filters = filters;
        _store = store;
        _logger = logger;
        Compute = compute;
        _filters.Changed += (_, _) => ScheduleRefresh();
    }

    /// <summary>Date du dernier calcul, affichée au pied du menu.</summary>
    public PlanetMapComputeViewModel Compute { get; }

    /// <summary>Minerais de tous les groupes.</summary>
    public IEnumerable<PlanetLayerItemViewModel> Items => LayerGroups.SelectMany(g => g.Items);

    /// <summary>Groupes du menu « Couches » : minerais de vaisseau, à pied, pour véhicule.</summary>
    public ObservableCollection<PlanetLayerGroupViewModel> LayerGroups { get; } = [];

    /// <summary>Colonne de gauche du menu : minerais de vaisseau.</summary>
    public ObservableCollection<PlanetLayerGroupViewModel> LayerGroupsLeft { get; } = [];

    /// <summary>Colonne de droite du menu : minerais à pied et pour véhicule (les lieux suivent).</summary>
    public ObservableCollection<PlanetLayerGroupViewModel> LayerGroupsRight { get; } = [];

    [ObservableProperty]
    private string _layersLabel = "Couches · 0";

    /// <summary>Amas à dessiner : minerais cochés, filtres appliqués.</summary>
    [ObservableProperty]
    private IReadOnlyList<PlanetMapMark> _marks = [];

    /// <summary>Le sadaryx est coché : bandeau d'avertissement.</summary>
    [ObservableProperty]
    private bool _isSadaryxChecked;

    /// <summary>La dolivine est cochée : bandeau d'avertissement.</summary>
    [ObservableProperty]
    private bool _isDolivineChecked;

    /// <summary>Le menu a des minerais, mais aucun n'est coché.</summary>
    [ObservableProperty]
    private bool _hasNothingChecked;

    /// <summary>Nombre d'amas affichés, et dans la vue.</summary>
    [ObservableProperty]
    private string _clusterCount = "0 amas affiché";

    /// <summary>Le menu est ouvert.</summary>
    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlacesGroupChecked))]
    private bool _showHubs = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlacesGroupChecked))]
    private bool _showHiddenPlaces;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlacesGroupChecked))]
    private bool _showNoSheetPlaces;

    [ObservableProperty]
    private string _hubCount = "";

    [ObservableProperty]
    private string _hiddenCount = "";

    [ObservableProperty]
    private string _noSheetCount = "";

    /// <summary>Case du groupe « Lieux » : à moitié pleine quand une partie est cochée.</summary>
    public bool? PlacesGroupChecked
    {
        get => ShowHubs && ShowHiddenPlaces && ShowNoSheetPlaces ? true : ShowHubs || ShowHiddenPlaces || ShowNoSheetPlaces ? null : false;
        set
        {
            var on = value == true;
            ShowHubs = on;
            ShowHiddenPlaces = on;
            ShowNoSheetPlaces = on;
        }
    }

    [RelayCommand]
    private void ToggleOpen() => IsOpen = !IsOpen;

    /// <summary>« Recalculer » du pied du menu : tous les minerais de la version chargée.</summary>
    [RelayCommand]
    private void Recompute()
    {
        Compute.RecomputeAll();
        IsOpen = false;
    }

    [RelayCommand]
    private void UncheckAll()
    {
        foreach (var group in LayerGroups)
        {
            group.IsChecked = false;
        }
    }

    /// <summary>Coche ce minerai seul et ferme le menu.</summary>
    public void CheckOnly(string key)
    {
        // lu par UpdateGroups si le menu n'est pas encore construit (premier affichage de l'écran)
        _checkedMinerals.Clear();
        _checkedMinerals.Add(key);
        foreach (var item in Items.ToList())
        {
            item.IsChecked = string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase);
        }
        IsOpen = false;
    }

    /// <summary>Coche la couche d'un lieu : un lieu caché ou sans fiche n'est dessiné que si elle est cochée.</summary>
    public void ShowPlaceLayer(PlanetMapPlace place)
    {
        if (place.IsHub)
        {
            return;
        }
        if (place.Kind.Length > 0)
        {
            ShowHiddenPlaces = true;
        }
        else
        {
            ShowNoSheetPlaces = true;
        }
    }

    /// <summary>Met le menu à jour d'après la base de la carte : comptes des lieux et liste des minerais.</summary>
    public void Update()
    {
        UpdatePlaceCounts();
        UpdateGroups();
    }

    private static Color MineralColor(string key) =>
        Application.Current is { } app && app.TryGetResource($"Sx.Mineral.{key.ToLowerInvariant()}", ThemeVariant.Dark, out var v) && v is Color c
            ? c
            : Color.FromRgb(0xA4, 0xAC, 0xBA);

    /// <summary>
    /// Refait le menu « Couches » quand la liste des minerais change (lecture du p4k, première base) ; les cases cochées pendant la session
    /// sont gardées.
    /// </summary>
    private void UpdateGroups()
    {
        var keys = _session.Summary.MineralInfos.Select(i => i.Key)
            .Concat(_session.MineralKeys)
            .Concat(_session.Summary.Minerals.Select(m => m.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var current = Items.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Count == 0 || (current.SetEquals(keys) && current.Count == keys.Count))
        {
            return;
        }
        LayerGroups.Clear();
        LayerGroupsLeft.Clear();
        LayerGroupsRight.Clear();
        foreach (var (kind, label) in new[]
                 {
                     (MiningKind.ShipOrSurface, "Minerais de vaisseau"), (MiningKind.Fps, "Minerais à pied"), (MiningKind.GroundVehicle, "Minerais pour véhicule"),
                 })
        {
            var items = keys.Where(k => _session.MiningKindOf(k) == kind)
                .Select(CreateItem)
                .OrderBy(i => i.Name, StringComparer.CurrentCulture)
                .ToList();
            if (items.Count > 0)
            {
                var group = new PlanetLayerGroupViewModel(label, items);
                LayerGroups.Add(group);
                (kind == MiningKind.ShipOrSurface ? LayerGroupsLeft : LayerGroupsRight).Add(group);
            }
        }
        ScheduleRefresh();
    }

    private PlanetLayerItemViewModel CreateItem(string key)
    {
        var item = new PlanetLayerItemViewModel(key, _session.MineralName(key), MineralColor(key)) { IsChecked = _checkedMinerals.Contains(key) };
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(PlanetLayerItemViewModel.IsChecked))
            {
                return;
            }
            if (item.IsChecked)
            {
                _checkedMinerals.Add(item.Key);
            }
            else
            {
                _checkedMinerals.Remove(item.Key);
            }
            ScheduleRefresh();
        };
        return item;
    }

    private void UpdatePlaceCounts()
    {
        HubCount = _session.Places.Count(p => p.IsHub).ToString("N0", CultureInfo.CurrentCulture);
        HiddenCount = _session.Places.Count(p => !p.IsHub && p.Kind.Length > 0).ToString("N0", CultureInfo.CurrentCulture);
        NoSheetCount = _session.Places.Count(p => !p.IsHub && p.Kind.Length == 0).ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>Recharge les amas d'un minerai (nouveau calcul enregistré).</summary>
    public void InvalidateClusters(string key)
    {
        _clusters.Remove(key);
        ScheduleRefresh();
    }

    /// <summary>Regroupe les changements (cases de groupe, glissement d'un curseur) en un seul calcul des amas.</summary>
    private void ScheduleRefresh()
    {
        if (_refreshPosted)
        {
            return;
        }
        _refreshPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshPosted = false;
            _ = RefreshMarksAsync();
        }, DispatcherPriority.Background);
    }

    private async Task RefreshMarksAsync()
    {
        var version = ++_refreshVersion;
        var filter = _filters.Build();
        var items = Items.Where(i => i.IsChecked).ToList();
        LayersLabel = $"Couches · {items.Count}";
        IsSadaryxChecked = items.Any(i => string.Equals(i.Key, UnreliableMineral, StringComparison.OrdinalIgnoreCase));
        IsDolivineChecked = items.Any(i => string.Equals(i.Key, GrassMineral, StringComparison.OrdinalIgnoreCase));
        HasNothingChecked = LayerGroups.Count > 0 && items.Count == 0;
        try
        {
            foreach (var item in items.Where(i => !_clusters.ContainsKey(i.Key)))
            {
                _clusters[item.Key] = await _store.GetClustersAsync(item.Key);
                if (version != _refreshVersion)
                {
                    return;
                }
            }
            var sources = items.Select(i => (Color: i.Color.ToUInt32(), Clusters: _clusters.GetValueOrDefault(i.Key) ?? [])).ToList();
            var marks = await Task.Run(() => BuildMarks(sources, filter));
            if (version != _refreshVersion)
            {
                return;
            }
            Marks = marks;
            _shownCount = marks.Count;
            UpdateClusterCount();

            // comptes du menu : après une courte pause, pour ne pas compter à chaque pas d'un curseur
            await Task.Delay(150);
            if (version != _refreshVersion)
            {
                return;
            }
            var counts = await _store.CountClustersAsync(filter);
            if (version != _refreshVersion)
            {
                return;
            }
            var computed = _session.Summary.Minerals.Where(m => m.Status == PlanetMineralStatus.Done).Select(m => m.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Items)
            {
                item.Count = computed.Contains(item.Key) ? counts.GetValueOrDefault(item.Key).ToString("N0", CultureInfo.CurrentCulture) : "à calculer";
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture des amas impossible");
        }
    }

    private static List<PlanetMapMark> BuildMarks(IReadOnlyList<(uint Color, IReadOnlyList<PlanetMapCluster> Clusters)> sources, PlanetClusterFilter filter)
    {
        var marks = new List<PlanetMapMark>();
        foreach (var (color, clusters) in sources)
        {
            foreach (var c in clusters)
            {
                if (filter.Matches(c))
                {
                    marks.Add(new PlanetMapMark(UnitVector.FromPosition(c.X, c.Y, c.Z), color, filter.RocksOf(c), c));
                }
            }
        }
        return marks;
    }

    /// <summary>Nombre d'amas dans la vue, donné par la carte après chaque image.</summary>
    public void SetVisibleCount(int count)
    {
        _visibleCount = count;
        UpdateClusterCount();
    }

    private void UpdateClusterCount() =>
        ClusterCount = Items.Any(i => i.IsChecked)
            ? $"{_shownCount.ToString("N0", CultureInfo.CurrentCulture)} amas · {_visibleCount.ToString("N0", CultureInfo.CurrentCulture)} dans la vue"
            : "0 amas affiché";
}
