using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

// Onglet « Meilleur loadout » du bloc du bas (étape 5, décisions du 2026-12-08) : critères, recherche annulable hors du thread d'UI, résultats
// « Mes vaisseaux » et « Nouveaux loadouts », chargement d'un résultat dans le bloc Loadout.
public partial class MiningTabViewModel
{
    private const string BestModelsSetting = "Mining.Best.Models";
    private const string BestOperatorsSetting = "Mining.Best.Operators";
    private const string BestCriterionSetting = "Mining.Best.Criterion";
    private const string BestGadgetSetting = "Mining.Best.Gadget";

    /// <summary>Nouveaux loadouts affichés avant « Afficher plus ».</summary>
    private const int NewLoadoutsShown = 5;

    private IReadOnlyList<MiningShipModel> _models = [];

    /// <summary>Modèles choisis par l'utilisateur (ou relus des réglages) ; null tant qu'il n'a pas choisi : ses modèles, ou tous s'il n'en a pas.</summary>
    private HashSet<string>? _bestModelKeys;

    private bool _bestSettingsRestored;
    private CancellationTokenSource? _bestSearch;
    private MiningSearchRequest? _bestRequest;
    private MiningSearchResult? _bestResult;
    private string? _bestInputsKey;
    private MiningCatalog? _bestCatalog;
    private string? _bestCurrentKey;

    /// <summary>Empreinte de <see cref="_player"/> pour la recherche, recalculée à chaque nouvel instantané.</summary>
    private MiningPlayerData? _playerKeySource;
    private string _playerKey = string.Empty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBreakableTab))] private bool _isBestTab;
    [ObservableProperty] private int _bestOperators = 3;
    [ObservableProperty] private MiningSearchCriterion _bestCriterion = MiningSearchCriterion.MaxMass;
    [ObservableProperty] private MiningSearchGadgetMode _bestGadgetMode = MiningSearchGadgetMode.Rock;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BestSearchButtonText))] private bool _isBestSearching;
    [ObservableProperty] private bool _hasBestResult;
    [ObservableProperty] private bool _isBestStale;
    [ObservableProperty] private string _bestCombinationsText = string.Empty;
    [ObservableProperty] private string _bestCaption = string.Empty;
    [ObservableProperty] private string? _bestMessage;
    [ObservableProperty] private bool _hasBestCriterionColumn;
    [ObservableProperty] private string _bestCriterionTitle = string.Empty;
    [ObservableProperty] private string _bestDifficultyTitle = "Difficulté";
    [ObservableProperty] private bool _hasBestCurrentApart;
    [ObservableProperty] private string _bestOwnedEmptyText = string.Empty;
    [ObservableProperty] private string _bestNewEmptyText = string.Empty;
    [ObservableProperty] private bool _canShowMoreBest;
    [ObservableProperty] private bool _showAllNewLoadouts;

    public bool IsBreakableTab => !IsBestTab;
    public string BestSearchButtonText => IsBestSearching ? "Annuler" : "Chercher";
    public bool HasBestMessage => !string.IsNullOrEmpty(BestMessage);
    public bool HasBestOwnedEmptyText => BestOwnedEmptyText.Length > 0;
    public bool HasBestNewEmptyText => BestNewEmptyText.Length > 0;

    public ObservableCollection<FilterChipViewModel> BestModelChips { get; } = [];
    public ObservableCollection<FilterChipViewModel> BestOperatorChips { get; } = [];
    public ObservableCollection<FilterChipViewModel> BestCriterionChips { get; } = [];
    public ObservableCollection<FilterChipViewModel> BestGadgetChips { get; } = [];

    /// <summary>Loadout affiché, à part en tête quand l'écran montre un modèle (« Tous les vaisseaux de minage »).</summary>
    public ObservableCollection<MiningBestLoadoutRowViewModel> BestCurrentRows { get; } = [];

    public ObservableCollection<MiningBestLoadoutRowViewModel> BestOwnedRows { get; } = [];
    public ObservableCollection<MiningBestLoadoutRowViewModel> BestNewRows { get; } = [];

    partial void OnBestMessageChanged(string? value) => OnPropertyChanged(nameof(HasBestMessage));
    partial void OnBestOwnedEmptyTextChanged(string value) => OnPropertyChanged(nameof(HasBestOwnedEmptyText));
    partial void OnBestNewEmptyTextChanged(string value) => OnPropertyChanged(nameof(HasBestNewEmptyText));

    [RelayCommand]
    private void ShowBreakableTab() => IsBestTab = false;

    [RelayCommand]
    private void ShowBestTab()
    {
        IsBestTab = true;
        UpdateBestCaption();
    }

    [RelayCommand]
    private void ShowMoreBest()
    {
        ShowAllNewLoadouts = true;
        RenderBestResult();
    }

    // ---------- Critères ----------

    /// <summary>Relit les critères enregistrés, une fois.</summary>
    private async Task RestoreBestSettingsAsync()
    {
        if (_bestSettingsRestored)
        {
            return;
        }
        _bestSettingsRestored = true;
        var models = await _settings.GetAsync(BestModelsSetting);
        var operators = await _settings.GetAsync(BestOperatorsSetting);
        var criterion = await _settings.GetAsync(BestCriterionSetting);
        var gadget = await _settings.GetAsync(BestGadgetSetting);
        if (!string.IsNullOrEmpty(models))
        {
            _bestModelKeys = models.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        }
        if (int.TryParse(operators, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0)
        {
            BestOperators = count;
        }
        if (Enum.TryParse<MiningSearchCriterion>(criterion, out var savedCriterion))
        {
            BestCriterion = savedCriterion;
        }
        if (Enum.TryParse<MiningSearchGadgetMode>(gadget, out var savedGadget))
        {
            BestGadgetMode = savedGadget;
        }
    }

    private void SaveBestSettings()
    {
        if (_bestModelKeys != null)
        {
            _ = _settings.SetAsync(BestModelsSetting, string.Join('\n', _bestModelKeys.Order(StringComparer.Ordinal)));
        }
        _ = _settings.SetAsync(BestOperatorsSetting, BestOperators.ToString(CultureInfo.InvariantCulture));
        _ = _settings.SetAsync(BestCriterionSetting, BestCriterion.ToString());
        _ = _settings.SetAsync(BestGadgetSetting, BestGadgetMode.ToString());
    }

    /// <summary>Modèles de vaisseau (catalogue et vaisseaux possédés) et puces des critères. Rappelé à chaque nouveau catalogue ou nouvelles données.</summary>
    private void BuildBestChips()
    {
        _models = MiningShipModel.Build(_catalog, _player.Ships);
        var ownedKeys = _player.Ships
            .Select(ship => _models.FirstOrDefault(model => model.Contains(ship.Ports.FirstOrDefault()?.ShipGuid))?.Key)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var selected = _bestModelKeys ?? (ownedKeys.Count > 0 ? ownedKeys : _models.Select(model => model.Key).ToHashSet(StringComparer.Ordinal));

        Replace(BestModelChips, _models
            .OrderBy(model => model.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(model => new MiningModelChipViewModel(model, ToggleBestModel) { IsSelected = selected.Contains(model.Key) }));

        var maxOperators = Math.Max(1, _models.Select(model => model.Ports.Count).DefaultIfEmpty(1).Max());
        if (BestOperatorChips.Count != maxOperators)
        {
            Replace(BestOperatorChips, Enumerable.Range(1, maxOperators)
                .Select(count => new FilterChipViewModel(count.ToString(CultureInfo.InvariantCulture), count.ToString(CultureInfo.InvariantCulture), PickBestOperators)));
        }
        foreach (var chip in BestOperatorChips)
        {
            chip.IsSelected = chip.Key == Math.Min(BestOperators, maxOperators).ToString(CultureInfo.InvariantCulture);
        }

        if (BestCriterionChips.Count == 0)
        {
            Replace(BestCriterionChips, new[]
            {
                new FilterChipViewModel(nameof(MiningSearchCriterion.MaxMass), "Masse max", PickBestCriterion),
                new FilterChipViewModel(nameof(MiningSearchCriterion.Extraction), "Extraction la plus rapide", PickBestCriterion),
                new FilterChipViewModel(nameof(MiningSearchCriterion.Instability), "Instabilité la plus faible", PickBestCriterion),
            });
        }
        foreach (var chip in BestCriterionChips)
        {
            chip.IsSelected = chip.Key == BestCriterion.ToString();
        }
        RefreshBestGadgetChips();
    }

    /// <summary>Puces du gadget : la première rappelle le gadget du bloc Rocher.</summary>
    private void RefreshBestGadgetChips()
    {
        var rockLabel = $"Celui du rocher ({SelectedGadget?.Gadget?.Name ?? "aucun"})";
        if (BestGadgetChips.Count == 0 || BestGadgetChips[0].Label != rockLabel)
        {
            Replace(BestGadgetChips, new[]
            {
                new FilterChipViewModel(nameof(MiningSearchGadgetMode.Rock), rockLabel, PickBestGadget),
                new FilterChipViewModel(nameof(MiningSearchGadgetMode.Best), "Le meilleur", PickBestGadget),
                new FilterChipViewModel(nameof(MiningSearchGadgetMode.None), "Aucun", PickBestGadget),
            });
        }
        foreach (var chip in BestGadgetChips)
        {
            chip.IsSelected = chip.Key == BestGadgetMode.ToString();
        }
    }

    private void ToggleBestModel(string? key)
    {
        if (key == null)
        {
            return;
        }
        var chip = BestModelChips.FirstOrDefault(candidate => candidate.Key == key);
        if (chip == null)
        {
            return;
        }
        chip.IsSelected = !chip.IsSelected;
        _bestModelKeys = BestModelChips.Where(candidate => candidate.IsSelected).Select(candidate => candidate.Key!).ToHashSet(StringComparer.Ordinal);
        SaveBestSettings();
    }

    private void PickBestOperators(string? key)
    {
        if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
        {
            BestOperators = count;
            foreach (var chip in BestOperatorChips)
            {
                chip.IsSelected = chip.Key == key;
            }
            SaveBestSettings();
        }
    }

    private void PickBestCriterion(string? key)
    {
        if (Enum.TryParse<MiningSearchCriterion>(key, out var criterion))
        {
            BestCriterion = criterion;
            foreach (var chip in BestCriterionChips)
            {
                chip.IsSelected = chip.Key == key;
            }
            SaveBestSettings();
        }
    }

    private void PickBestGadget(string? key)
    {
        if (Enum.TryParse<MiningSearchGadgetMode>(key, out var mode))
        {
            BestGadgetMode = mode;
            RefreshBestGadgetChips();
            SaveBestSettings();
        }
    }

    // ---------- Recherche ----------

    /// <summary>« Chercher », ou « Annuler » pendant une recherche.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchBestAsync()
    {
        if (_bestSearch != null)
        {
            await _bestSearch.CancelAsync();
            return;
        }
        if (SelectedRock?.Rock is not { } rock || Parts.Count == 0)
        {
            BestMessage = "Choisissez un rocher dans le bloc Rocher.";
            return;
        }
        var keys = BestModelChips.Where(chip => chip.IsSelected).Select(chip => chip.Key!).ToHashSet(StringComparer.Ordinal);
        if (keys.Count == 0)
        {
            BestMessage = "Choisissez au moins un vaisseau.";
            return;
        }

        var sample = new MiningRockSample(rock, Parts.Select(part => part.Percentage).ToList(), Mass ?? 1f);
        var request = new MiningSearchRequest(sample, Mass, BestCriterion, BestGadgetMode, SelectedGadget?.Gadget, ActiveModulesOn, BestOperators, _models, keys);
        var inputsKey = BestInputsKey(request.GadgetMode);
        var catalog = _catalog;
        var player = _player;

        using var search = new CancellationTokenSource();
        _bestSearch = search;
        IsBestSearching = true;
        BestMessage = null;
        try
        {
            var result = await Task.Run(() => MiningLoadoutSearch.Run(catalog, player, request, search.Token), search.Token);
            _bestRequest = request;
            _bestResult = result;
            _bestInputsKey = inputsKey;
            _bestCatalog = catalog;
            ShowAllNewLoadouts = false;
            HasBestResult = true;
            IsBestStale = false;
            RenderBestResult();
        }
        catch (OperationCanceledException)
        {
            // Les résultats précédents restent affichés
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Recherche du meilleur loadout impossible");
            BestMessage = "La recherche a échoué.";
        }
        finally
        {
            _bestSearch = null;
            IsBestSearching = false;
        }
    }

    /// <summary>
    /// Ce dont dépendent les résultats : rocher, composition, masse, modules actifs, si la recherche le suit, le gadget du rocher, et les vaisseaux et
    /// pièces du joueur. S'il change, les résultats sont gardés et signalés périmés.
    /// </summary>
    private string BestInputsKey(MiningSearchGadgetMode gadgetMode) =>
        string.Join('|',
            SelectedRock?.Rock.Id ?? string.Empty,
            string.Join(';', Parts.Select(part => part.Percentage.ToString(CultureInfo.InvariantCulture))),
            Mass?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            ActiveModulesOn,
            gadgetMode == MiningSearchGadgetMode.Rock ? SelectedGadget?.Gadget?.Id ?? string.Empty : string.Empty,
            PlayerSearchKey());

    /// <summary>
    /// Empreinte des données du joueur qui changent les résultats : vaisseaux, têtes et modules montés (ou loadout en attente), pièces hors vaisseau et
    /// leur nombre. L'emplacement des pièces et le nom des vaisseaux, seulement affichés, n'en font pas partie.
    /// </summary>
    private string PlayerSearchKey()
    {
        if (ReferenceEquals(_playerKeySource, _player))
        {
            return _playerKey;
        }
        var ships = _player.Ships
            .Select(ship => string.Join(',',
                ship.Ship.Entitlement.Urn,
                ship.LoadoutError ? "!" : ship.Heads == null ? "?" : string.Join('+', ship.Heads.Select(head => string.Join(':',
                    head.PortPath,
                    head.Laser?.Id,
                    head.CraftedPowerFactor.ToString(CultureInfo.InvariantCulture),
                    string.Join('&', head.Modules.Select(module => module.Id)))))))
            .Order(StringComparer.Ordinal);
        var items = _player.Items
            .Select(item => string.Join(':', item.Laser?.Id ?? item.Modifier?.Id, item.Count, item.CraftedPowerFactor.ToString(CultureInfo.InvariantCulture)))
            .Order(StringComparer.Ordinal);
        _playerKey = string.Join(';', ships) + "/" + string.Join(';', items);
        _playerKeySource = _player;
        return _playerKey;
    }

    /// <summary>Appelé à chaque changement du loadout, du rocher, de la masse, du gadget ou des données du joueur.</summary>
    private void OnBestInputsChanged()
    {
        RefreshBestGadgetChips();
        if (_bestRequest != null)
        {
            IsBestStale = BestInputsKey(_bestRequest.GadgetMode) != _bestInputsKey || !ReferenceEquals(_catalog, _bestCatalog);
            // Le loadout affiché est réévalué pour la comparaison, avec le rocher de la recherche
            if (CurrentLoadoutKey() != _bestCurrentKey)
            {
                RenderBestResult();
            }
        }
        UpdateBestCaption();
    }

    /// <summary>Rocher des résultats (ou, sans résultat, celui du bloc Rocher) : nom, détail, masse et résistance de base.</summary>
    private void UpdateBestCaption()
    {
        var sample = _bestRequest?.Sample
                     ?? (SelectedRock?.Rock is { } rock && Parts.Count > 0
                         ? new MiningRockSample(rock, Parts.Select(part => part.Percentage).ToList(), Mass ?? 1f)
                         : null);
        if (sample == null)
        {
            BestCaption = string.Empty;
            return;
        }
        var mass = (_bestRequest != null ? _bestRequest.Mass : Mass) is { } m ? $"{MiningLabels.Mass(m)} kg" : "sans masse";
        BestCaption = $"{sample.Rock.Name} · {MiningLabels.RockDetail(sample.Rock)} · {mass} · résistance de base "
                      + MiningLabels.Percent(MiningCalculator.BaseResistance(sample));
    }

    // ---------- Résultats ----------

    private void RenderBestResult()
    {
        if (_bestRequest is not { } request || _bestResult is not { } result)
        {
            return;
        }
        HasBestCriterionColumn = request.Criterion != MiningSearchCriterion.MaxMass;
        BestCriterionTitle = request.Criterion == MiningSearchCriterion.Extraction ? "Extraction" : "Instabilité";
        BestDifficultyTitle = request.Mass is { } mass ? $"À {MiningLabels.Mass(mass)} kg" : "Difficulté";
        BestCombinationsText = $"{result.Combinations.ToString("N0", MiningLabels.French)} combinaisons testées";

        var current = EvaluateCurrentLoadout(request);
        _bestCurrentKey = CurrentLoadoutKey();

        // Mes vaisseaux : le loadout affiché d'un vaisseau possédé y est classé ; celui d'un modèle est à part, en tête
        var owned = result.Owned.Select(entry => (Entry: (MiningSearchOwnedEntry?)entry, Loadout: entry.Best)).ToList();
        var currentApart = current != null && !IsOwnedShipsMode;
        if (current != null && !currentApart)
        {
            var index = owned.FindIndex(item => item.Loadout == null || MiningLoadoutSearch.Compare(current, item.Loadout, request) < 0);
            owned.Insert(index < 0 ? owned.Count : index, (null, current));
        }

        HasBestCurrentApart = currentApart;
        Replace(BestCurrentRows, currentApart ? new[] { CurrentRow("—", current!, request) } : Array.Empty<MiningBestLoadoutRowViewModel>());

        var ownedRows = new List<MiningBestLoadoutRowViewModel>();
        var rank = 1;
        foreach (var (entry, loadout) in owned)
        {
            if (entry == null)
            {
                ownedRows.Add(CurrentRow((rank++).ToString(CultureInfo.InvariantCulture), loadout!, request));
            }
            else if (loadout == null)
            {
                ownedRows.Add(new MiningBestLoadoutRowViewModel
                {
                    Rank = "—",
                    ShipName = OwnedName(entry.Ship),
                    Badges = [new MiningBestBadge(entry.Status ?? string.Empty, MiningBestBadgeKind.Neutral)],
                });
            }
            else
            {
                ownedRows.Add(OwnedRow((rank++).ToString(CultureInfo.InvariantCulture), loadout, request));
            }
        }
        Replace(BestOwnedRows, ownedRows);
        BestOwnedEmptyText = ownedRows.Count > 0
            ? string.Empty
            : _player.Ships.Count == 0 ? "Aucun vaisseau de minage possédé." : "Aucun de tes vaisseaux n'est parmi les vaisseaux choisis.";

        var shown = ShowAllNewLoadouts ? result.New : result.New.Take(NewLoadoutsShown).ToList();
        Replace(BestNewRows, shown.Select((loadout, i) => NewRow((i + 1).ToString(CultureInfo.InvariantCulture), loadout, request)));
        CanShowMoreBest = !ShowAllNewLoadouts && result.New.Count > NewLoadoutsShown;
        BestNewEmptyText = result.New.Count > 0
            ? string.Empty
            : request.Mass is { } m && request.Criterion != MiningSearchCriterion.MaxMass
                ? $"Aucun nouveau loadout ne brise ce rocher à {MiningLabels.Mass(m)} kg."
                : "Aucun nouveau loadout ne fait mieux qu'avec tes équipements.";
        UpdateBestCaption();
    }

    /// <summary>Loadout affiché (têtes du bloc Loadout et gadget du bloc Rocher), évalué avec le rocher de la recherche.</summary>
    private MiningSearchLoadout? EvaluateCurrentLoadout(MiningSearchRequest request)
    {
        if (SelectedShip is not { } option || Heads.Count == 0)
        {
            return null;
        }
        var guid = option.Owned?.Ports.FirstOrDefault()?.ShipGuid ?? option.ModelGuid;
        var model = _models.FirstOrDefault(candidate => candidate.Contains(guid));
        if (model == null)
        {
            return null;
        }
        var heads = Heads
            .Select(head => head.IsActive && head.Laser != null
                ? new MiningSearchHead(head.Laser, head.CraftedPowerFactor, head.Slots.Select(slot => slot.Module).ToList())
                : null)
            .ToList();
        return MiningLoadoutSearch.Evaluate(model, option.Owned, heads, SelectedGadget?.Gadget, request);
    }

    private string CurrentLoadoutKey() =>
        SelectedShip is { } option
            ? option.Key + "|" + ActiveModulesOn + "|" + SelectedGadget?.Gadget?.Id + "|" + string.Join('|', Heads.Select(head =>
                head.IsActive && head.Laser != null
                    ? head.Laser.Id + ":" + head.CraftedPowerFactor.ToString(CultureInfo.InvariantCulture) + ":"
                      + string.Join(',', head.Slots.Select(slot => slot.Module?.Id ?? "-"))
                    : "-"))
            : string.Empty;

    private MiningBestLoadoutRowViewModel CurrentRow(string rank, MiningSearchLoadout loadout, MiningSearchRequest request) =>
        Row(rank, SelectedShip?.DisplayName ?? loadout.Model.Name, VariantsToolTip(loadout.Model), loadout, request,
            [new MiningBestBadge("Loadout affiché", MiningBestBadgeKind.Success)], [], isCurrent: true, load: null);

    private MiningBestLoadoutRowViewModel OwnedRow(string rank, MiningSearchLoadout loadout, MiningSearchRequest request)
    {
        var lines = GroupChanges(loadout.Changes);
        var badges = loadout.Changes.Count switch
        {
            0 => new[] { new MiningBestBadge("Aucun meilleur choix avec tes équipements", MiningBestBadgeKind.Neutral) },
            1 => new[] { new MiningBestBadge($"1 changement : {lines[0]}", MiningBestBadgeKind.Info) },
            var count => new[] { new MiningBestBadge($"{count} changements", MiningBestBadgeKind.Info) },
        };
        return Row(rank, loadout.Ship != null ? OwnedName(loadout.Ship) : loadout.Model.Name, null, loadout, request, badges,
            loadout.Changes.Count > 1 ? lines : [], isCurrent: false, load: new RelayCommand(() => LoadBestLoadout(loadout)));
    }

    private MiningBestLoadoutRowViewModel NewRow(string rank, MiningSearchLoadout loadout, MiningSearchRequest request)
    {
        var badges = new List<MiningBestBadge>();
        if (loadout.ShipMissing)
        {
            badges.Add(new MiningBestBadge("Vaisseau non possédé", MiningBestBadgeKind.Warning));
        }
        badges.AddRange(loadout.Missing.Select(missing => new MiningBestBadge($"Manque {missing.Count} {ShortName(missing.Name)}", MiningBestBadgeKind.Neutral)));
        return Row(rank, loadout.Ship != null ? OwnedName(loadout.Ship) : loadout.Model.Name, VariantsToolTip(loadout.Model), loadout, request, badges, [],
            isCurrent: false, load: new RelayCommand(() => LoadBestLoadout(loadout)));
    }

    private static MiningBestLoadoutRowViewModel Row(string rank, string shipName, string? toolTip, MiningSearchLoadout loadout, MiningSearchRequest request,
        IReadOnlyList<MiningBestBadge> badges, IReadOnlyList<string> changeLines, bool isCurrent, IRelayCommand? load)
    {
        var result = loadout.Result;
        var active = loadout.Heads.Select((head, index) => (Head: head, Index: index + 1)).Where(item => item.Head != null).ToList();
        var names = active.Select((item, i) => new MiningBestHeadName(ShortName(item.Head!.Laser.Name), item.Head.IsCrafted, i == 0)).ToList();

        // « Têtes 1 et 2 · Rieger-C3 ×2, Focus III · gadget Sabir »
        var parts = new List<string>();
        if (loadout.Heads.Count > 1 && active.Count > 0)
        {
            var indexes = active.Select(item => item.Index.ToString(CultureInfo.InvariantCulture)).ToList();
            parts.Add(indexes.Count == 1 ? $"Tête {indexes[0]}" : $"Têtes {string.Join(", ", indexes.Take(indexes.Count - 1))} et {indexes[^1]}");
        }
        var modules = active.SelectMany(item => item.Head!.Modules.OfType<MiningModifier>())
            .GroupBy(module => module.Name)
            .Select(group => group.Count() > 1 ? $"{ShortName(group.Key)} ×{group.Count()}" : ShortName(group.Key))
            .ToList();
        parts.Add(active.Count == 0 ? "aucune tête active" : modules.Count > 0 ? string.Join(", ", modules) : "aucun module");
        parts.Add(loadout.Gadget is { } gadget ? $"gadget {gadget.Name}" : "sans gadget");

        var criterion = request.Criterion switch
        {
            MiningSearchCriterion.Extraction => MiningLabels.Number(loadout.Extraction),
            // Sans masse, l'instabilité n'a pas de valeur : son facteur par rapport au rocher seul (décision du 2026-12-09)
            MiningSearchCriterion.Instability => request.Mass != null
                ? MiningLabels.Number(result.Instability, 1)
                : MiningLabels.Factor(result.BaseInstability > 0 ? result.Instability / result.BaseInstability : 1f),
            _ => string.Empty,
        };

        return new MiningBestLoadoutRowViewModel
        {
            Rank = rank,
            IsCurrent = isCurrent,
            ShipName = shipName,
            ShipToolTip = toolTip,
            HeadNames = names,
            Detail = string.Join(" · ", parts),
            Badges = badges,
            ChangeLines = changeLines,
            HasResult = true,
            OperatorsText = loadout.Operators.ToString(CultureInfo.InvariantCulture),
            MaxMassText = $"{MiningLabels.Mass(result.MaxMass)} kg",
            CriterionText = criterion,
            HasCriterion = request.Criterion != MiningSearchCriterion.MaxMass,
            Difficulty = request.Mass != null ? result.Difficulty : null,
            Minutes = request.Mass != null ? result.Minutes : null,
            LoadCommand = load,
        };
    }

    /// <summary>Changements identiques regroupés : « 2 Surge Module (Lorville) en tête 1 » (décision du 2026-12-09).</summary>
    private static IReadOnlyList<string> GroupChanges(IReadOnlyList<string> changes) =>
        changes.GroupBy(change => change, StringComparer.Ordinal)
            .Select(group => group.Count() > 1 ? $"{group.Count()} {group.Key}" : group.Key)
            .ToList();

    /// <summary>« Argo MOLE « Taupe » » pour un vaisseau renommé, comme la liste des vaisseaux du bloc Loadout.</summary>
    private static string OwnedName(MiningOwnedShip ship) =>
        ship.Ship.HasCustomName ? $"{ship.Ship.Shipname} « {ship.Name} »" : ship.Name;

    private static string? VariantsToolTip(MiningShipModel model) =>
        model.VariantNames.Count > 1 ? "Variantes : " + string.Join(", ", model.VariantNames) : null;

    /// <summary>« Helix II » pour « Helix II Mining Laser », « Rieger-C3 » pour « Rieger-C3 Module ».</summary>
    private static string ShortName(string name)
    {
        foreach (var suffix in new[] { " Mining Laser", " Module" })
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && name.Length > suffix.Length)
            {
                return name[..^suffix.Length];
            }
        }
        return name;
    }

    // ---------- Charger dans l'écran ----------

    /// <summary>
    /// Remplit le bloc Loadout avec un résultat : le vaisseau possédé (« Mes vaisseaux ») ou la variante de base du modèle (« Tous les vaisseaux de
    /// minage »), ses têtes et leurs modules, et le gadget du résultat dans le bloc Rocher, pour retrouver ses valeurs à l'écran.
    /// </summary>
    private void LoadBestLoadout(MiningSearchLoadout loadout)
    {
        MiningShipOption? option;
        if (loadout.Ship is { } ship)
        {
            if (!IsOwnedShipsMode)
            {
                _userPickedShipMode = true;
                IsOwnedShipsMode = true;
                RefreshShipOptions();
            }
            option = ShipOptions.FirstOrDefault(candidate => ReferenceEquals(candidate.Owned, ship))
                     ?? ShipOptions.FirstOrDefault(candidate => candidate.Owned?.Ship.Entitlement.Urn == ship.Ship.Entitlement.Urn);
        }
        else
        {
            if (IsOwnedShipsMode)
            {
                _userPickedShipMode = true;
                IsOwnedShipsMode = false;
                RefreshShipOptions();
            }
            option = ShipOptions.FirstOrDefault(candidate => SameGuid(candidate.ModelGuid, loadout.Model.BaseGuid));
        }
        if (option == null)
        {
            BestMessage = "Ce vaisseau n'est plus dans la liste du bloc Loadout.";
            return;
        }

        _updatingShipOptions = true;
        try
        {
            SelectedShip = option;
        }
        finally
        {
            _updatingShipOptions = false;
        }
        BuildHeads(option);
        for (var i = 0; i < Heads.Count && i < loadout.Heads.Count; i++)
        {
            Heads[i].Apply(loadout.Heads[i]);
        }
        SelectedGadget = GadgetOptions.FirstOrDefault(candidate => candidate.Gadget?.Id == loadout.Gadget?.Id) ?? SelectedGadget;
        BestMessage = null;
        OnInputsChanged(breakableNow: true);
    }
}

/// <summary>Puce d'un modèle de vaisseau, avec ses variantes en infobulle.</summary>
public sealed class MiningModelChipViewModel(MiningShipModel model, Action<string?> toggle) : FilterChipViewModel(model.Key, model.Name, toggle)
{
    public string ToolTip { get; } = "Variantes : " + string.Join(", ", model.VariantNames);
}
