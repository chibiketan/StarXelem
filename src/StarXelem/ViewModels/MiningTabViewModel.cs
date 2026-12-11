using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.Logging;
using StarXelem.Services;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

/// <summary>
/// Écran Minage (maquette A v3, Documents/2026-12-08-maquettes-ecran-minage.html) : un loadout, un rocher et ses résultats, les lieux de la ressource
/// et le bloc du bas : rochers brisables et meilleur loadout. Les données du p4k viennent de la base ; celles du joueur de <see cref="IMiningLoadoutProvider"/>, dont
/// chaque publication met l'écran à jour.
/// </summary>
public partial class MiningTabViewModel : PageViewModelBase
{
    private readonly IMiningLoadoutProvider _provider;
    private readonly ISettingsService _settings;
    private readonly ILogger<MiningTabViewModel> _logger;

    private MiningCatalog _catalog = MiningCatalog.Empty;
    private MiningPlayerData _player = MiningPlayerData.Empty;
    private bool _isReady;
    private int _playerRefreshPending;

    [ObservableProperty] private bool _isLoadingCatalog = true;
    [ObservableProperty] private bool _hasCatalog;

    public MiningTabViewModel(IMiningLoadoutProvider provider, ISettingsService settings, ILogger<MiningTabViewModel> logger)
    {
        _provider = provider;
        _settings = settings;
        _logger = logger;

        BreakableNameColumn = new ColumnHeaderViewModel("Rocher", OnBreakableSortRequested);
        BreakableBaseResistanceColumn = new ColumnHeaderViewModel("Résistance de base", OnBreakableSortRequested);
        BreakableResistanceColumn = new ColumnHeaderViewModel("Résistance avec le loadout", OnBreakableSortRequested);
        BreakableMaxMassColumn = new ColumnHeaderViewModel("Masse max brisable", OnBreakableSortRequested);
        BreakableDifficultyColumn = new ColumnHeaderViewModel("Difficulté", OnBreakableSortRequested);
        BreakableMinutesColumn = new ColumnHeaderViewModel("Temps", OnBreakableSortRequested);

        // Publication possible depuis n'importe quel thread : l'écran se met à jour sur le thread d'UI, une fois par rafale.
        _provider.Changed += (_, _) =>
        {
            if (Interlocked.Exchange(ref _playerRefreshPending, 1) == 0)
            {
                Dispatcher.UIThread.Post(() => _ = RefreshFromProviderAsync(), DispatcherPriority.Background);
            }
        };
    }

    public override string Name => "Minage";
    protected override string NavIconData => "M4 20l9-9M14 4c3 1 5 3 6 6l-3 1-4-4z";
    public override IVisualSourceViewModel Icon => new FluentIconVisualViewModel(FluentIcons.Common.Symbol.Target);

    /// <summary>Fraîcheur des vaisseaux du joueur, comme sur les autres écrans.</summary>
    public DataFreshnessViewModel Freshness { get; } = new();

    protected override async Task OnFirstShowAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            await LoadCatalogAsync();
            _isReady = true;
            await RefreshFromProviderAsync();
            // Arrivée depuis Blueprints avant le premier affichage
            TrySelectPendingResource();
        });
    }

    /// <summary>Lit le catalogue (après une reconstruction de la base, le fournisseur en relit un nouveau) et prépare les listes du p4k.</summary>
    private async Task LoadCatalogAsync()
    {
        IsLoadingCatalog = true;
        try
        {
            _catalog = await _provider.GetCatalogAsync();
            HasCatalog = _catalog.Rocks.Count > 0;
            BuildRockOptions();
            BuildResourceOptions();
            BuildGadgetOptions();
            await RestoreRockStateAsync();
            await RestoreBestSettingsAsync();
            BuildBestChips();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chargement du catalogue de minage impossible");
        }
        finally
        {
            IsLoadingCatalog = false;
        }
    }

    /// <summary>Nouvelles données du joueur (vaisseaux, loadouts, objets) ou nouveau catalogue.</summary>
    private async Task RefreshFromProviderAsync()
    {
        Interlocked.Exchange(ref _playerRefreshPending, 0);
        if (!_isReady)
        {
            return;
        }
        try
        {
            var catalog = await _provider.GetCatalogAsync();
            if (!ReferenceEquals(catalog, _catalog))
            {
                await LoadCatalogAsync();
            }
            _player = _provider.Current;
            if (_player.ShipsFetchedAt is { } fetchedAt)
            {
                Freshness.Update(fetchedAt, _player.ShipsFromCache);
            }
            else
            {
                Freshness.Clear();
            }
            RefreshGadgetCounts();
            RefreshShipOptions();
            BuildBestChips();
            OnBestInputsChanged();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Mise à jour des données de minage du joueur impossible");
        }
    }

    /// <summary>Contexte des listes de choix des têtes et des modules.</summary>
    private MiningChoiceContext ChoiceContext() => new(_catalog, _player, SelectedShip?.Name ?? string.Empty);

    /// <summary>Recalcule tout ce qui dépend du loadout, du rocher, de la masse ou du gadget.</summary>
    private void OnInputsChanged(bool breakableNow = false)
    {
        if (!_isReady)
        {
            return;
        }
        foreach (var head in Heads)
        {
            head.RefreshStats(ActiveModulesOn);
        }
        OnPropertyChanged(nameof(ActiveHeadsSummary));
        OnPropertyChanged(nameof(OperatorsNeeded));
        RecalculateRock();
        ScheduleBreakable(breakableNow ? TimeSpan.Zero : SelectionDelay);
        OnBestInputsChanged();
    }

    /// <summary>Têtes actives avec leurs modules.</summary>
    private IReadOnlyList<MiningHeadSetup> ActiveSetups() =>
        Heads.Select(head => head.ToSetup(ActiveModulesOn)).OfType<MiningHeadSetup>().ToList();

    private static ObservableCollection<T> Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
        return target;
    }
}
