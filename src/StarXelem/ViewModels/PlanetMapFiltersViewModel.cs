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

    /// <summary>
    /// Crans du curseur en SCU, le dernier voulant dire « et plus ». Le plus gros rocher d'un amas fait de 0,97 à 27,5 SCU, moins de 2 dans la plupart des amas et plus de 16 dans 1 % :
    /// les crans sont serrés en bas.
    /// </summary>
    private static readonly int[] ScuSteps = [1, 2, 3, 4, 5, 6, 8, 10, 15, 20, 25];

    private HashSet<string> _gemMinerals = [];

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

    /// <summary>Certitude de la règle de la roche nue : Sûre, Incertaine.</summary>
    public ObservableCollection<FilterChipViewModel> CertaintyChips { get; } = [];

    /// <summary>Dernier cran du curseur en SCU.</summary>
    public double ScuLastStep => ScuSteps.Length - 1;

    /// <summary>Cran de la borne basse en SCU (rang dans <see cref="ScuSteps"/>).</summary>
    [ObservableProperty]
    private double _scuMinStep;

    /// <summary>Cran de la borne haute en SCU.</summary>
    [ObservableProperty]
    private double _scuMaxStep = ScuSteps.Length - 1;

    [ObservableProperty]
    private string _scuRangeText = "1 à 25 SCU et plus";

    private bool HasScuFilter => ScuMinStep > 0 || ScuMaxStep < ScuLastStep;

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

    partial void OnScuMinStepChanged(double value) => OnFiltersChanged();

    partial void OnScuMaxStepChanged(double value) => OnFiltersChanged();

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
        ScuRangeText = $"{ScuSteps[(int)ScuMinStep]} à {ScuSteps[(int)ScuMaxStep]} SCU{(ScuMaxStep >= ScuLastStep ? " et plus" : "")}";
        RocksRangeText = $"{RocksMin:0} à {(RocksMax >= RocksMaxBound ? $"{RocksMaxBound:0} et plus" : RocksMax.ToString("0", CultureInfo.CurrentCulture))}";
        SlopeRangeText = $"{SlopeMin:0}° à {(SlopeMax >= SlopeMaxBound ? $"{SlopeMaxBound:0}° et plus" : $"{SlopeMax:0}°")}";
        FilterCount = (ConfidenceChips.Any(c => c.IsSelected) ? 1 : 0) + (HasScuFilter ? 1 : 0)
                      + (RocksMin > 1 || RocksMax < RocksMaxBound ? 1 : 0) + (SlopeMin > 0 || SlopeMax < SlopeMaxBound ? 1 : 0)
                      + (ApplyRule ? 0 : 1) + (CertaintyChips.Any(c => c.IsSelected) ? 1 : 0);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Filtre des réglages du panneau de droite.</summary>
    public PlanetClusterFilter Build() => new(
        ApplyRule,
        ConfidenceChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRockConfidence>(c.Key!)).ToHashSet(),
        _gemMinerals,
        ScuMinStep > 0 ? ScuSteps[(int)ScuMinStep] : null,
        ScuMaxStep < ScuLastStep ? ScuSteps[(int)ScuMaxStep] : null,
        RocksMin > 1 ? (int)RocksMin : null,
        RocksMax < RocksMaxBound ? (int)RocksMax : null,
        SlopeMin > 0 ? SlopeMin : null,
        SlopeMax < SlopeMaxBound ? SlopeMax : null,
        CertaintyChips.Where(c => c.IsSelected).Select(c => Enum.Parse<PlanetRuleCertainty>(c.Key!)).ToHashSet());

    /// <summary>Minerais à gemmes, que le filtre en SCU laisse passer.</summary>
    public void SetGemMinerals(IEnumerable<string> minerals)
    {
        var gems = minerals.ToHashSet();
        if (_gemMinerals.SetEquals(gems))
        {
            return;
        }
        _gemMinerals = gems;
        if (HasScuFilter)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
