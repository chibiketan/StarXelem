using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Onglet « Filtres » du panneau de droite.</summary>
public sealed partial class PlanetMapFiltersViewModel : ObservableObject
{
    private const double RocksMaxBound = 9;
    private const double SlopeMaxBound = 60;

    private Dictionary<string, int[]> _sizeIndices = [];

    public PlanetMapFiltersViewModel()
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

    /// <summary>Un réglage a changé.</summary>
    public event EventHandler? Changed;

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

    partial void OnApplyRuleChanged(bool value) => OnFiltersChanged();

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
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Filtre des réglages du panneau de droite.</summary>
    public PlanetClusterFilter Build() => new(
        ApplyRule,
        ConfidenceChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRockConfidence>(c.Key!)).ToHashSet(),
        SizeChips.Where(c => c.IsSelected).SelectMany(c => _sizeIndices.GetValueOrDefault(c.Key!) ?? []).ToHashSet(),
        RocksMin > 1 ? (int)RocksMin : null,
        RocksMax < RocksMaxBound ? (int)RocksMax : null,
        SlopeMin > 0 ? SlopeMin : null,
        SlopeMax < SlopeMaxBound ? SlopeMax : null,
        CertaintyChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRuleCertainty>(c.Key!)).ToHashSet());

    /// <summary>Puces de taille : une par taille de modèle.</summary>
    public void SetModels(IReadOnlyList<PlanetMapRockModel> models)
    {
        var groups = models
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
    }
}
