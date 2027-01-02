using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

// Onglet « Rochers brisables » : chaque rocher listé avec le loadout affiché et le gadget choisi. Calcul hors du thread d'interface, différé et
// annulable (filtrage différé de la charte).
public partial class MiningTabViewModel
{
    private static readonly TimeSpan SelectionDelay = TimeSpan.FromMilliseconds(120);
    private static readonly string[] Placements = ["Asteroid", "Surface"];
    private static readonly string[] Rarities = ["Legendary", "Epic", "Rare", "Uncommon", "Common"];

    private readonly HashSet<string> _selectedRarities = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hiddenPlacements = new(StringComparer.Ordinal);
    private CancellationTokenSource? _breakableCts;
    private bool _updatingBreakableSelection;

    [ObservableProperty] private bool _isComputingBreakable;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasBreakableCount))] private int? _breakableCount;
    [ObservableProperty] private string _loadoutSummaryText = string.Empty;
    [ObservableProperty] private ColumnHeaderViewModel _breakableDifficultyColumn = null!;
    [ObservableProperty] private MiningBreakableRowViewModel? _selectedBreakableRow;

    public bool HasBreakableCount => BreakableCount != null;

    public ColumnHeaderViewModel BreakableNameColumn { get; }
    public ColumnHeaderViewModel BreakableBaseResistanceColumn { get; }
    public ColumnHeaderViewModel BreakableResistanceColumn { get; }
    public ColumnHeaderViewModel BreakableMaxMassColumn { get; }
    public ColumnHeaderViewModel BreakableMinutesColumn { get; }

    public ObservableCollection<FilterChipViewModel> RarityChips { get; } = [];
    public ObservableCollection<FilterChipViewModel> PlacementChips { get; } = [];
    public ObservableCollection<MiningBreakableRowViewModel> BreakableRows { get; } = [];

    private IEnumerable<ColumnHeaderViewModel> BreakableColumns =>
    [
        BreakableNameColumn, BreakableBaseResistanceColumn, BreakableResistanceColumn, BreakableMaxMassColumn, BreakableDifficultyColumn,
        BreakableMinutesColumn,
    ];

    /// <summary>Puces de rareté (« Toutes », puis de la plus rare à la plus commune) et de placement (les deux enclenchées au départ).</summary>
    private void BuildBreakableChips()
    {
        RarityChips.Clear();
        RarityChips.Add(new FilterChipViewModel(null, "Toutes", ToggleRarity) { IsSelected = true });
        foreach (var rarity in Rarities.Where(rarity => RockOptions.Any(option => option.Rock.Rarity == rarity)))
        {
            RarityChips.Add(new FilterChipViewModel(rarity, MiningLabels.RarityTitle(rarity), ToggleRarity));
        }
        PlacementChips.Clear();
        foreach (var placement in Placements.Where(placement => RockOptions.Any(option => option.Rock.Placement == placement)))
        {
            PlacementChips.Add(new FilterChipViewModel(placement, MiningLabels.PlacementTitle(placement), TogglePlacement)
                { IsSelected = !_hiddenPlacements.Contains(placement) });
        }
    }

    private void ToggleRarity(string? key)
    {
        if (key == null)
        {
            _selectedRarities.Clear();
        }
        else if (!_selectedRarities.Remove(key))
        {
            _selectedRarities.Add(key);
        }
        ScheduleBreakable(SelectionDelay);
    }

    private void TogglePlacement(string? key)
    {
        if (key != null && !_hiddenPlacements.Remove(key))
        {
            _hiddenPlacements.Add(key);
        }
        ScheduleBreakable(SelectionDelay);
    }

    /// <summary>Tri en trois temps : croissant, décroissant, puis ordre par défaut (difficulté).</summary>
    private void OnBreakableSortRequested(ColumnHeaderViewModel column)
    {
        ListSortDirection? next = column.SortDirection switch
        {
            null => ListSortDirection.Ascending,
            ListSortDirection.Ascending => ListSortDirection.Descending,
            _ => null,
        };
        foreach (var header in BreakableColumns)
        {
            header.SortDirection = null;
        }
        column.SortDirection = next;
        ScheduleBreakable(SelectionDelay);
    }

    partial void OnSelectedBreakableRowChanged(MiningBreakableRowViewModel? value)
    {
        if (_updatingBreakableSelection || value == null || value.Rock.Id == SelectedRock?.Rock.Id)
        {
            return;
        }
        // Une ligne choisie charge ce rocher dans le bloc Rocher, comme la liste des rochers.
        SelectedRock = RockOptions.FirstOrDefault(option => option.Rock.Id == value.Rock.Id);
    }

    /// <summary>
    /// Planifie le calcul de l'onglet : toute demande encore en attente ou en cours est annulée, de sorte qu'une rafale de modifications ne produit qu'un
    /// seul calcul, après la dernière. À appeler depuis le thread d'interface.
    /// </summary>
    private void ScheduleBreakable(TimeSpan delay)
    {
        if (!_isReady)
        {
            return;
        }
        _breakableCts?.Cancel();
        var cts = new CancellationTokenSource();
        _breakableCts = cts;

        UpdateBreakableCaptions();
        var sorted = BreakableColumns.FirstOrDefault(column => column.SortDirection != null);
        // Copie de l'état : le calcul qui suit ne lit aucune propriété du ViewModel.
        var criteria = new BreakableCriteria(
            RockOptions.Select(option => option.Rock).ToList(),
            ActiveSetups(),
            SelectedGadget?.Gadget,
            Mass,
            _selectedRarities.Count == 0 ? null : _selectedRarities.ToHashSet(),
            _hiddenPlacements.ToHashSet(),
            SortOf(sorted),
            sorted?.SortDirection ?? ListSortDirection.Ascending);

        IsComputingBreakable = true;
        _ = RunBreakableAsync(criteria, delay, cts.Token);
    }

    private async Task RunBreakableAsync(BreakableCriteria criteria, TimeSpan delay, CancellationToken token)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, token);
            }
            var outcome = await Task.Run(() => ComputeBreakable(criteria), token);
            await Dispatcher.UIThread.InvokeAsync(() => DisplayBreakable(outcome, token), DispatcherPriority.Background);
        }
        catch (OperationCanceledException)
        {
            // Remplacée par une demande plus récente : comportement normal.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Calcul des rochers brisables impossible");
        }
        finally
        {
            // Une demande annulée a forcément une remplaçante, qui reste propriétaire de l'indicateur.
            if (!token.IsCancellationRequested)
            {
                Dispatcher.UIThread.Post(() => IsComputingBreakable = false, DispatcherPriority.MaxValue);
            }
        }
    }

    /// <summary>
    /// Pour chaque rocher : plages de résistance et de masse max entre la composition la moins résistante et la plus résistante ; difficulté et temps à la
    /// masse saisie avec la composition moyenne.
    /// </summary>
    private static BreakableOutcome ComputeBreakable(BreakableCriteria criteria)
    {
        var placed = criteria.Rocks
            .Where(rock => !criteria.HiddenPlacements.Contains(rock.Placement))
            .Select(rock => BuildBreakableRow(rock, criteria))
            .ToList();
        var rarityCounts = placed.GroupBy(row => row.Rock.Rarity, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count());
        var rows = SortBreakable(placed.Where(row => criteria.Rarities == null || criteria.Rarities.Contains(row.Rock.Rarity)), criteria).ToList();
        int? breakable = criteria.Mass == null ? null : rows.Count(row => row.Difficulty is { } difficulty && difficulty != MiningDifficulty.Impossible);
        return new BreakableOutcome(rows, rarityCounts, placed.Count, breakable);
    }

    private static MiningBreakableRowViewModel BuildBreakableRow(MiningRock rock, BreakableCriteria criteria)
    {
        var mass = criteria.Mass ?? 1f;
        var least = MiningCalculator.Compute(
            new MiningRockSample(rock, MiningCalculator.ReferencePercentages(rock, MiningReferenceComposition.LeastResistant), mass), criteria.Heads, criteria.Gadget);
        var most = MiningCalculator.Compute(
            new MiningRockSample(rock, MiningCalculator.ReferencePercentages(rock, MiningReferenceComposition.MostResistant), mass), criteria.Heads, criteria.Gadget);
        var average = criteria.Mass is { } enteredMass
            ? MiningCalculator.Compute(
                new MiningRockSample(rock, MiningCalculator.ReferencePercentages(rock, MiningReferenceComposition.Average), enteredMass), criteria.Heads, criteria.Gadget)
            : null;
        return new MiningBreakableRowViewModel
        {
            Rock = rock,
            BaseResistanceMin = least.BaseResistance,
            BaseResistanceMax = most.BaseResistance,
            ResistanceMin = least.Resistance,
            ResistanceMax = most.Resistance,
            MaxMassMin = most.MaxMass,
            MaxMassMax = least.MaxMass,
            Difficulty = average?.Difficulty,
            Minutes = average?.Minutes,
        };
    }

    /// <summary>Tri de la colonne choisie (valeurs absentes en dernier), sinon par difficulté, temps, masse max décroissante, rareté et nom.</summary>
    private static IEnumerable<MiningBreakableRowViewModel> SortBreakable(IEnumerable<MiningBreakableRowViewModel> rows, BreakableCriteria criteria)
    {
        var descending = criteria.Direction == ListSortDirection.Descending;
        IOrderedEnumerable<MiningBreakableRowViewModel> ordered = criteria.Sort switch
        {
            BreakableSort.Name => descending
                ? rows.OrderByDescending(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase),
            BreakableSort.BaseResistance => Order(rows, row => row.BaseResistanceMin, row => row.BaseResistanceMax, descending),
            BreakableSort.Resistance => Order(rows, row => row.ResistanceMin, row => row.ResistanceMax, descending),
            BreakableSort.MaxMass => Order(rows, row => row.MaxMassMin, row => row.MaxMassMax, descending),
            BreakableSort.Difficulty => Order(rows, row => row.Difficulty is { } d ? (float)d : null, row => row.Minutes, descending),
            BreakableSort.Minutes => Order(rows, row => row.Minutes, row => row.MaxMassMin, descending),
            _ => rows
                .OrderBy(row => row.Difficulty == null)
                .ThenBy(row => row.Difficulty)
                .ThenBy(row => row.Minutes == null)
                .ThenBy(row => row.Minutes)
                .ThenByDescending(row => row.MaxMassMin),
        };
        return ordered
            .ThenBy(row => MiningLabels.RarityRank(row.Rock.Rarity))
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Rock.IsNyx1)
            .ThenBy(row => row.Rock.Placement, StringComparer.Ordinal)
            .ThenBy(row => row.Rock.IsRcd);
    }

    private static IOrderedEnumerable<MiningBreakableRowViewModel> Order(IEnumerable<MiningBreakableRowViewModel> rows,
        Func<MiningBreakableRowViewModel, float?> first, Func<MiningBreakableRowViewModel, float?> second, bool descending)
    {
        var withNullsLast = rows.OrderBy(row => first(row) == null);
        return descending
            ? withNullsLast.ThenByDescending(first).ThenByDescending(second)
            : withNullsLast.ThenBy(first).ThenBy(second);
    }

    private void DisplayBreakable(BreakableOutcome outcome, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return;
        }
        foreach (var chip in RarityChips)
        {
            chip.Count = chip.Key == null ? outcome.PlacedCount : outcome.RarityCounts.GetValueOrDefault(chip.Key);
            chip.IsSelected = chip.Key == null ? _selectedRarities.Count == 0 : _selectedRarities.Contains(chip.Key);
        }
        foreach (var chip in PlacementChips)
        {
            chip.IsSelected = chip.Key != null && !_hiddenPlacements.Contains(chip.Key);
        }
        BreakableCount = outcome.BreakableCount;

        _updatingBreakableSelection = true;
        try
        {
            Replace(BreakableRows, outcome.Rows);
            SelectedBreakableRow = BreakableRows.FirstOrDefault(row => row.Rock.Id == SelectedRock?.Rock.Id);
        }
        finally
        {
            _updatingBreakableSelection = false;
        }
    }

    /// <summary>Rappel du loadout appliqué et titre de la colonne de difficulté, qui dépendent de la masse saisie.</summary>
    private void UpdateBreakableCaptions()
    {
        var ship = SelectedShip?.DisplayName ?? "aucun vaisseau";
        var indexes = ActiveHeadIndexes();
        var heads = indexes.Count switch
        {
            0 => "aucune tête active",
            1 => $"tête {indexes[0]}",
            _ => $"têtes {string.Join(", ", indexes.Take(indexes.Count - 1))} et {indexes[^1]}",
        };
        var gadget = SelectedGadget?.Gadget is { } g ? $"gadget {g.Name}" : "sans gadget";
        var mass = Mass is { } m ? $"masse de référence {MiningLabels.Mass(m)} kg" : "sans masse de référence";
        LoadoutSummaryText = $"Loadout affiché : {ship}, {heads} · {gadget} · {mass}";

        var title = Mass is { } reference ? $"À {MiningLabels.Mass(reference)} kg, composition moyenne" : "Difficulté";
        if (BreakableDifficultyColumn.Title != title)
        {
            var direction = BreakableDifficultyColumn.SortDirection;
            BreakableDifficultyColumn = new ColumnHeaderViewModel(title, OnBreakableSortRequested) { SortDirection = direction };
        }
    }

    private BreakableSort SortOf(ColumnHeaderViewModel? column)
    {
        if (column == null)
        {
            return BreakableSort.Default;
        }
        if (column == BreakableNameColumn)
        {
            return BreakableSort.Name;
        }
        if (column == BreakableBaseResistanceColumn)
        {
            return BreakableSort.BaseResistance;
        }
        if (column == BreakableResistanceColumn)
        {
            return BreakableSort.Resistance;
        }
        if (column == BreakableMaxMassColumn)
        {
            return BreakableSort.MaxMass;
        }
        return column == BreakableDifficultyColumn ? BreakableSort.Difficulty : BreakableSort.Minutes;
    }

    private enum BreakableSort
    {
        Default,
        Name,
        BaseResistance,
        Resistance,
        MaxMass,
        Difficulty,
        Minutes,
    }

    private sealed record BreakableCriteria(
        IReadOnlyList<MiningRock> Rocks,
        IReadOnlyList<MiningHeadSetup> Heads,
        MiningModifier? Gadget,
        float? Mass,
        HashSet<string>? Rarities,
        HashSet<string> HiddenPlacements,
        BreakableSort Sort,
        ListSortDirection Direction);

    private sealed record BreakableOutcome(
        IReadOnlyList<MiningBreakableRowViewModel> Rows,
        IReadOnlyDictionary<string, int> RarityCounts,
        int PlacedCount,
        int? BreakableCount);
}
