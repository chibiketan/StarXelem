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

/// <summary>Menu « Couches », filtres du panneau de droite et amas dessinés sur la carte.</summary>
public partial class PlanetMapTabViewModel
{
    /// <summary>Minerai trouvé en jeu, mais dont des amas prévus étaient vides (défaut signalé au studio, STARC-227257) : bandeau d'avertissement.</summary>
    private const string UnreliableMineral = "sadaryx";

    /// <summary>Minerai qui demande de l'herbe, estimée d'après la pluie seulement : bandeau d'avertissement.</summary>
    private const string GrassMineral = "dolivine";

    private const double RocksMaxBound = 9;
    private const double SlopeMaxBound = 60;

    private readonly Dictionary<string, IReadOnlyList<PlanetMapCluster>> _clusters = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checkedMinerals = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, MiningKind> _miningKinds = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int[]> _sizeIndices = [];
    private bool _refreshPosted;
    private int _refreshVersion;
    private int _shownCount;
    private int _visibleCount;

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

    /// <summary>Aucun minerai coché, et pas de panneau de calcul : « Aucun minerai affiché ».</summary>
    [ObservableProperty]
    private bool _isEmptyHintVisible;

    // ------------------------------------------------------------------ lieux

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

    // ------------------------------------------------------------------ filtres

    /// <summary>Confiance : Forte, Moyenne, Faible.</summary>
    public ObservableCollection<FilterChipViewModel> ConfidenceChips { get; } = [];

    /// <summary>Taille des rochers, une puce par taille de modèle.</summary>
    public ObservableCollection<FilterChipViewModel> SizeChips { get; } = [];

    /// <summary>Certitude de la règle de la roche nue : Sûre, Incertaine.</summary>
    public ObservableCollection<FilterChipViewModel> CertaintyChips { get; } = [];

    [ObservableProperty]
    private double _rocksMin = 1;

    [ObservableProperty]
    private double _rocksMax = RocksMaxBound;

    [ObservableProperty]
    private double _slopeMin;

    [ObservableProperty]
    private double _slopeMax = SlopeMaxBound;

    [ObservableProperty]
    private bool _applyRule = true;

    [ObservableProperty]
    private string _rocksRangeText = "1 à 9 et plus";

    [ObservableProperty]
    private string _slopeRangeText = "0° à 60° et plus";

    /// <summary>Nombre de filtres actifs (onglet « Filtres N »).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilters))]
    private int _filterCount;

    public bool HasFilters => FilterCount > 0;

    partial void OnRocksMinChanged(double value) => OnFiltersChanged();

    partial void OnRocksMaxChanged(double value) => OnFiltersChanged();

    partial void OnSlopeMinChanged(double value) => OnFiltersChanged();

    partial void OnSlopeMaxChanged(double value) => OnFiltersChanged();

    partial void OnApplyRuleChanged(bool value)
    {
        OnFiltersChanged();
        UpdateSelection();
    }

    partial void OnPanelChanged(PlanetComputePanel value) => UpdateEmptyHint();

    private void InitFilters()
    {
        foreach (var (key, label) in new[] { (nameof(PlanetRockConfidence.Strong), "Forte"), (nameof(PlanetRockConfidence.Medium), "Moyenne"),
                     (nameof(PlanetRockConfidence.Weak), "Faible") })
        {
            ConfidenceChips.Add(new FilterChipViewModel(key, label, k => ToggleChip(ConfidenceChips, k)));
        }
        foreach (var (key, label) in new[] { (nameof(PlanetRuleCertainty.Sure), "Sûre"), (nameof(PlanetRuleCertainty.Uncertain), "Incertaine") })
        {
            CertaintyChips.Add(new FilterChipViewModel(key, label, k => ToggleChip(CertaintyChips, k)));
        }
    }

    private void ToggleChip(IEnumerable<FilterChipViewModel> chips, string? key)
    {
        foreach (var chip in chips.Where(c => c.Key == key))
        {
            chip.IsSelected = !chip.IsSelected;
        }
        OnFiltersChanged();
    }

    private void OnFiltersChanged()
    {
        RocksRangeText = $"{RocksMin:0} à {(RocksMax >= RocksMaxBound ? $"{RocksMaxBound:0} et plus" : RocksMax.ToString("0", CultureInfo.CurrentCulture))}";
        SlopeRangeText = $"{SlopeMin:0}° à {(SlopeMax >= SlopeMaxBound ? $"{SlopeMaxBound:0}° et plus" : $"{SlopeMax:0}°")}";
        FilterCount = (ConfidenceChips.Any(c => c.IsSelected) ? 1 : 0) + (SizeChips.Any(c => c.IsSelected) ? 1 : 0)
                      + (RocksMin > 1 || RocksMax < RocksMaxBound ? 1 : 0) + (SlopeMin > 0 || SlopeMax < SlopeMaxBound ? 1 : 0)
                      + (ApplyRule ? 0 : 1) + (CertaintyChips.Any(c => c.IsSelected) ? 1 : 0);
        ScheduleRefresh();
    }

    /// <summary>Filtre des réglages du panneau de droite.</summary>
    private PlanetClusterFilter BuildFilter() => new(
        ApplyRule,
        ConfidenceChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRockConfidence>(c.Key!)).ToHashSet(),
        SizeChips.Where(c => c.IsSelected).SelectMany(c => _sizeIndices.GetValueOrDefault(c.Key!) ?? []).ToHashSet(),
        RocksMin > 1 ? (int)RocksMin : null,
        RocksMax < RocksMaxBound ? (int)RocksMax : null,
        SlopeMin > 0 ? SlopeMin : null,
        SlopeMax < SlopeMaxBound ? SlopeMax : null,
        CertaintyChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRuleCertainty>(c.Key!)).ToHashSet());

    /// <summary>Coche les minerais donnés (capture d'écran du CLI, « Voir sur la carte »).</summary>
    public void CheckLayers(IEnumerable<string> keys)
    {
        var set = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in LayerGroups.SelectMany(g => g.Items).Where(i => set.Contains(i.Key)))
        {
            item.IsChecked = true;
        }
    }

    /// <summary>Ouvre la fiche de l'amas affiché le plus proche du centre demandé (capture d'écran du CLI).</summary>
    public void SelectClusterNearCenter()
    {
        if (CenterRequest is not { } center || Marks.Count == 0)
        {
            return;
        }
        var c = PlanetMapView.ToVector(center.Latitude, center.Longitude);
        var best = Marks.MaxBy(m => m.Point.X * c.X + m.Point.Y * c.Y + m.Point.Z * c.Z);
        OnMapItemClicked(best);
    }

    [RelayCommand]
    private void UncheckAll()
    {
        foreach (var group in LayerGroups)
        {
            group.IsChecked = false;
        }
    }

    /// <summary>Clé, nom et type de minage des minerais connus (database.db).</summary>
    private async Task LoadMineralNamesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var all = await _signatures.GetAllAsync(cancellationToken);
            _mineralNames = all.GroupBy(s => s.MineralKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().MineralName, StringComparer.OrdinalIgnoreCase);
            _miningKinds = all.GroupBy(s => s.MineralKey, StringComparer.OrdinalIgnoreCase)
                .Where(g => Enum.TryParse<MiningKind>(g.First().MiningType, out _))
                .ToDictionary(g => g.Key, g => Enum.Parse<MiningKind>(g.First().MiningType), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Noms des minerais indisponibles");
        }
    }

    /// <summary>Type de minage d'un minerai : celui de la base, sinon déduit de la signature de Nyx I.</summary>
    private MiningKind MiningKindOf(string key) =>
        _miningKinds.TryGetValue(key, out var kind)
            ? kind
            : _summary.MineralInfos.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase))?.Signature switch
            {
                PlanetRockSignatures.Fps => MiningKind.Fps,
                PlanetRockSignatures.GroundVehicle => MiningKind.GroundVehicle,
                _ => MiningKind.ShipOrSurface,
            };

    private static string KindLabel(MiningKind kind) => kind switch
    {
        MiningKind.Fps => "minerai à pied",
        MiningKind.GroundVehicle => "minerai pour véhicule",
        _ => "minerai de vaisseau",
    };

    private static Color MineralColor(string key) =>
        Application.Current is { } app && app.TryGetResource($"Sx.Mineral.{key.ToLowerInvariant()}", ThemeVariant.Dark, out var v) && v is Color c
            ? c
            : Color.FromRgb(0xA4, 0xAC, 0xBA);

    /// <summary>
    /// Refait le menu « Couches » quand la liste des minerais change (lecture du p4k, première base) ; les cases cochées pendant la session
    /// sont gardées.
    /// </summary>
    private void BuildLayers()
    {
        var keys = _summary.MineralInfos.Select(i => i.Key)
            .Concat(_mineralKeys)
            .Concat(_summary.Minerals.Select(m => m.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var current = LayerGroups.SelectMany(g => g.Items).Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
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
            var items = keys.Where(k => MiningKindOf(k) == kind)
                .Select(k =>
                {
                    var item = new PlanetLayerItemViewModel(k, MineralName(k), MineralColor(k));
                    item.IsChecked = _checkedMinerals.Contains(k);
                    item.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(PlanetLayerItemViewModel.IsChecked))
                        {
                            if (item.IsChecked)
                            {
                                _checkedMinerals.Add(item.Key);
                            }
                            else
                            {
                                _checkedMinerals.Remove(item.Key);
                            }
                            ScheduleRefresh();
                        }
                    };
                    return item;
                })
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

    /// <summary>Puces de taille (une par taille de modèle) et comptes des lieux, d'après la base de la carte.</summary>
    private void BuildContextFilters()
    {
        var groups = _summary.Models
            .GroupBy(m => m.Size.ToString("0.0", CultureInfo.CurrentCulture) + " m")
            .OrderBy(g => g.Min(m => m.Size))
            .ToList();
        var labels = groups.Select(g => g.Key).ToList();
        if (!SizeChips.Select(c => c.Key).SequenceEqual(labels))
        {
            var selected = SizeChips.Where(c => c.IsSelected).Select(c => c.Key).ToHashSet();
            SizeChips.Clear();
            foreach (var label in labels)
            {
                SizeChips.Add(new FilterChipViewModel(label, label, k => ToggleChip(SizeChips, k)) { IsSelected = selected.Contains(label) });
            }
        }
        _sizeIndices = groups.ToDictionary(g => g.Key, g => g.Select(m => m.Index).ToArray());

        HubCount = Places.Count(p => p.IsHub).ToString("N0", CultureInfo.CurrentCulture);
        HiddenCount = Places.Count(p => !p.IsHub && p.Kind.Length > 0).ToString("N0", CultureInfo.CurrentCulture);
        NoSheetCount = Places.Count(p => !p.IsHub && p.Kind.Length == 0).ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>Recharge les amas d'un minerai (nouveau calcul enregistré).</summary>
    private void InvalidateClusters(string key)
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
        var filter = BuildFilter();
        var items = LayerGroups.SelectMany(g => g.Items).Where(i => i.IsChecked).ToList();
        LayersLabel = $"Couches · {items.Count}";
        IsSadaryxChecked = items.Any(i => string.Equals(i.Key, UnreliableMineral, StringComparison.OrdinalIgnoreCase));
        IsDolivineChecked = items.Any(i => string.Equals(i.Key, GrassMineral, StringComparison.OrdinalIgnoreCase));
        UpdateEmptyHint();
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
            var marks = await Task.Run(() =>
            {
                var list = new List<PlanetMapMark>();
                foreach (var (color, clusters) in sources)
                {
                    foreach (var c in clusters)
                    {
                        if (!filter.Matches(c))
                        {
                            continue;
                        }
                        var r = Math.Sqrt(c.X * c.X + c.Y * c.Y + c.Z * c.Z);
                        list.Add(new PlanetMapMark(new UnitVector(c.X / r, c.Y / r, c.Z / r), color, filter.RocksOf(c), c));
                    }
                }
                return list;
            });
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
            var computed = _summary.Minerals.Where(m => m.Status == PlanetMineralStatus.Done).Select(m => m.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var item in LayerGroups.SelectMany(g => g.Items))
            {
                item.Count = computed.Contains(item.Key) ? counts.GetValueOrDefault(item.Key).ToString("N0", CultureInfo.CurrentCulture) : "à calculer";
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture des amas impossible");
        }
    }

    /// <summary>Nombre d'amas dans la vue, donné par la carte après chaque image.</summary>
    public void SetVisibleCount(int count)
    {
        _visibleCount = count;
        UpdateClusterCount();
    }

    private void UpdateClusterCount() =>
        ClusterCount = LayerGroups.SelectMany(g => g.Items).Any(i => i.IsChecked)
            ? $"{_shownCount.ToString("N0", CultureInfo.CurrentCulture)} amas · {_visibleCount.ToString("N0", CultureInfo.CurrentCulture)} dans la vue"
            : "0 amas affiché";

    private void UpdateEmptyHint() =>
        IsEmptyHintVisible = Panel == PlanetComputePanel.None && !IsLoadingData && LayerGroups.Count > 0 && !LayerGroups.SelectMany(g => g.Items).Any(i => i.IsChecked);
}
