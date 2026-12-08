using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Mining;

namespace StarXelem.ViewModels;

// Bloc Rocher et résultats : rocher, masse, gadget, composition par palier, résistance, instabilité, puissance, difficulté et masse maximale.
public partial class MiningTabViewModel
{
    private const string RockSetting = "Mining.Rock";
    private const string MassSetting = "Mining.Mass";
    private const string GadgetSetting = "Mining.Gadget";
    private const string CompositionSetting = "Mining.Composition";

    // Groupe des rochers à miner en vaisseau, et rochers listés : ceux des presets de vaisseau et les variantes RCD (décision du 2026-12-08).
    private const string ShipMiningKind = "Ship";

    private bool _restoringRock;
    private bool _rockFromLocation;
    private bool _updatingMassText;

    [ObservableProperty] private MiningRockOption? _selectedRock;
    [ObservableProperty] private MiningGadgetOption? _selectedGadget;
    [ObservableProperty] private string _massText = string.Empty;
    [ObservableProperty] private float? _mass;

    [ObservableProperty] private string _inertText = "—";
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private string _resistanceValue = "—";
    [ObservableProperty] private string _resistanceBreakdown = string.Empty;
    [ObservableProperty] private string _instabilityValue = "—";
    [ObservableProperty] private string _instabilityBreakdown = string.Empty;
    [ObservableProperty] private string _powerValue = "—";
    [ObservableProperty] private string _powerBreakdown = string.Empty;

    [ObservableProperty] private bool _hasDifficulty;
    [ObservableProperty] private string _difficultyText = string.Empty;
    [ObservableProperty] private bool _isEasy;
    [ObservableProperty] private bool _isMedium;
    [ObservableProperty] private bool _isHard;
    [ObservableProperty] private bool _isVeryHard;
    [ObservableProperty] private bool _isImpossible;
    [ObservableProperty] private string _minutesValue = "—";
    [ObservableProperty] private string _netChargeValue = "—";
    [ObservableProperty] private string _netChargeBreakdown = string.Empty;
    [ObservableProperty] private int _scaleIndex = -1;
    [ObservableProperty] private double _scalePosition;
    [ObservableProperty] private string _difficultyHint = "Saisissez la masse du rocher.";

    [ObservableProperty] private string _maxMassValue = "—";
    [ObservableProperty] private bool _hasMaxMass;
    [ObservableProperty] private string _maxMassCaption = "Calcule la masse au-delà de laquelle ce rocher n'est plus brisable avec les têtes actives.";

    public ObservableCollection<MiningRockOption> RockOptions { get; } = [];
    public ObservableCollection<MiningGadgetOption> GadgetOptions { get; } = [];
    public ObservableCollection<MiningCompositionPartViewModel> Parts { get; } = [];

    /// <summary>« au moins 3 éléments ».</summary>
    public string MinimumElementsText => SelectedRock?.Rock.MinimumDistinctElements is > 0 and var count
        ? $"au moins {count} {(count > 1 ? "éléments" : "élément")}"
        : string.Empty;

    private void BuildRockOptions()
    {
        var shipRocks = _catalog.PresetRocks.Select(p => p.RockId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rocks = _catalog.Rocks
            .Where(rock => rock.MiningKind == ShipMiningKind && (shipRocks.Contains(rock.Id) || rock.IsRcd))
            .OrderBy(rock => rock.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(rock => rock.Placement, StringComparer.Ordinal)
            .ThenBy(rock => MiningLabels.RarityRank(rock.Rarity))
            .ThenBy(rock => rock.IsRcd)
            .ThenBy(rock => rock.TechnicalName, StringComparer.Ordinal)
            .Select(rock => new MiningRockOption(rock))
            .ToList();
        Replace(RockOptions, rocks);
        BuildBreakableChips();
    }

    private void BuildGadgetOptions()
    {
        var gadgets = _catalog.Gadgets
            .Where(MiningCatalogFilter.IsListed)
            .OrderBy(gadget => gadget.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(gadget => new MiningGadgetOption(gadget, 0));
        Replace(GadgetOptions, new[] { new MiningGadgetOption(null, 0) }.Concat(gadgets));
    }

    /// <summary>Nombre de chaque gadget possédé, d'après les objets du joueur.</summary>
    private void RefreshGadgetCounts()
    {
        var counts = _player.Items
            .Where(item => item.Modifier is { IsGadget: true })
            .GroupBy(item => item.Modifier!.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Count), StringComparer.OrdinalIgnoreCase);
        var selectedId = SelectedGadget?.Gadget?.Id;
        var options = GadgetOptions
            .Select(option => option with { OwnedCount = option.Gadget != null ? counts.GetValueOrDefault(option.Gadget.Id) : 0 })
            .ToList();
        if (options.SequenceEqual(GadgetOptions))
        {
            return;
        }
        _restoringRock = true;
        try
        {
            Replace(GadgetOptions, options);
            SelectedGadget = options.FirstOrDefault(option => option.Gadget?.Id == selectedId) ?? options.FirstOrDefault();
        }
        finally
        {
            _restoringRock = false;
        }
    }

    /// <summary>Relit le rocher, la composition, la masse et le gadget mémorisés ; au premier lancement, premier rocher et composition moyenne.</summary>
    private async Task RestoreRockStateAsync()
    {
        var rockId = await _settings.GetAsync(RockSetting);
        var massText = await _settings.GetAsync(MassSetting);
        var gadgetId = await _settings.GetAsync(GadgetSetting);
        var composition = await _settings.GetAsync(CompositionSetting);

        _restoringRock = true;
        try
        {
            SelectedGadget = GadgetOptions.FirstOrDefault(option => option.Gadget?.Id == gadgetId) ?? GadgetOptions.FirstOrDefault();
            if (float.TryParse(massText, NumberStyles.Float, CultureInfo.InvariantCulture, out var mass) && mass > 0)
            {
                SetMass(mass);
            }
            var rock = RockOptions.FirstOrDefault(option => option.Rock.Id == rockId) ?? RockOptions.FirstOrDefault();
            SelectedRock = rock;
            if (rock != null)
            {
                var saved = composition?.Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : float.NaN)
                    .ToList();
                var percentages = saved != null && saved.Count == rock.Rock.Parts.Count && saved.All(float.IsFinite) && rock.Rock.Id == rockId
                    ? (IReadOnlyList<float>)saved
                    : MiningCalculator.ReferencePercentages(rock.Rock, MiningReferenceComposition.Average);
                BuildParts(rock.Rock, percentages);
                SelectResourceOf(rock.Rock);
            }
        }
        finally
        {
            _restoringRock = false;
        }
        OnInputsChanged(breakableNow: true);
    }

    partial void OnSelectedRockChanged(MiningRockOption? value)
    {
        OnPropertyChanged(nameof(MinimumElementsText));
        if (_restoringRock || value == null)
        {
            return;
        }
        BuildParts(value.Rock, MiningCalculator.ReferencePercentages(value.Rock, MiningReferenceComposition.Average));
        if (!_rockFromLocation)
        {
            // La ressource des lieux suit le minerai principal du rocher choisi dans la liste.
            SelectResourceOf(value.Rock);
        }
        SaveRockState();
        OnInputsChanged();
    }

    partial void OnSelectedGadgetChanged(MiningGadgetOption? value)
    {
        if (_restoringRock)
        {
            return;
        }
        SaveRockState();
        OnInputsChanged();
    }

    partial void OnMassTextChanged(string value)
    {
        if (_updatingMassText)
        {
            return;
        }
        // Validé à la perte du focus : « 24 000 », « 24000 » ou « 24 000 kg ».
        var digits = new string(value.Where(c => char.IsDigit(c) || c is ',' or '.').ToArray()).Replace(',', '.');
        SetMass(float.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var mass) && mass > 0 ? mass : null);
        SaveRockState();
        OnInputsChanged();
    }

    private void SetMass(float? mass)
    {
        Mass = mass;
        _updatingMassText = true;
        MassText = mass is { } m ? MiningLabels.Mass(m) : string.Empty;
        _updatingMassText = false;
    }

    /// <summary>Charge un rocher depuis une ligne de « Où le trouver » : la ressource affichée ne change pas.</summary>
    private void LoadRockFromLocation(MiningRock rock)
    {
        var option = RockOptions.FirstOrDefault(o => o.Rock.Id == rock.Id);
        if (option == null)
        {
            return;
        }
        _rockFromLocation = true;
        try
        {
            SelectedRock = option;
        }
        finally
        {
            _rockFromLocation = false;
        }
    }

    [RelayCommand]
    private void ApplyAverageComposition() => ApplyReference(MiningReferenceComposition.Average);

    [RelayCommand]
    private void ApplyMostResistantComposition() => ApplyReference(MiningReferenceComposition.MostResistant);

    [RelayCommand]
    private void ApplyLeastResistantComposition() => ApplyReference(MiningReferenceComposition.LeastResistant);

    private void ApplyReference(MiningReferenceComposition kind)
    {
        if (SelectedRock?.Rock is not { } rock)
        {
            return;
        }
        BuildParts(rock, MiningCalculator.ReferencePercentages(rock, kind));
        SaveRockState();
        OnInputsChanged();
    }

    private void BuildParts(MiningRock rock, IReadOnlyList<float> percentages)
    {
        Replace(Parts, rock.Parts.Select((part, i) => new MiningCompositionPartViewModel(part, i < percentages.Count ? percentages[i] : part.MinPercentage,
            () =>
            {
                SaveRockState();
                OnInputsChanged();
            })));
    }

    private void SaveRockState()
    {
        if (_restoringRock)
        {
            return;
        }
        _ = _settings.SetAsync(RockSetting, SelectedRock?.Rock.Id ?? string.Empty);
        _ = _settings.SetAsync(MassSetting, Mass?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
        _ = _settings.SetAsync(GadgetSetting, SelectedGadget?.Gadget?.Id ?? string.Empty);
        _ = _settings.SetAsync(CompositionSetting,
            string.Join(';', Parts.Select(part => part.Percentage.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>Recalcule les résultats du bloc Rocher.</summary>
    private void RecalculateRock()
    {
        if (SelectedRock?.Rock is not { } rock || Parts.Count == 0)
        {
            HasResult = false;
            return;
        }
        var heads = ActiveSetups();
        var gadget = SelectedGadget?.Gadget;
        var percentages = Parts.Select(part => part.Percentage).ToList();
        var sample = new MiningRockSample(rock, percentages, Mass ?? 1f);
        var result = MiningCalculator.Compute(sample, heads, gadget);
        HasResult = true;

        // Composition : apport de chaque palier à la résistance de base, et part de l'inerte
        var curve = rock.Globals.ResistanceCurveFactor;
        foreach (var part in Parts)
        {
            var contribution = part.Percentage > 0 ? MathF.Pow(part.Percentage / 100f, curve) * part.Part.Element.Resistance : 0f;
            part.ContributionText = (contribution >= 0 ? "+" : "−") + MiningLabels.Percent(Math.Abs(contribution));
        }
        InertText = MiningLabels.Share(Math.Max(0f, 100f - percentages.Sum()));

        // Résistance et instabilité, avec le facteur de chaque tête active et du gadget
        ResistanceValue = MiningLabels.Number(result.Resistance * 100f, 1);
        ResistanceBreakdown = Breakdown($"Base {MiningLabels.Percent(result.BaseResistance)}", heads, gadget, MiningStat.Resistance);
        PowerValue = MiningLabels.Number(result.FracturePower);
        PowerBreakdown = heads.Count == 0 ? "Aucune tête active" : string.Join(" + ", heads.Select(PowerDetail));

        if (Mass is not { } mass)
        {
            InstabilityValue = "—";
            InstabilityBreakdown = "Dépend du volume du rocher : saisissez sa masse.";
            HasDifficulty = false;
            ScaleIndex = -1;
            DifficultyHint = "Saisissez la masse du rocher.";
            return;
        }

        InstabilityValue = MiningLabels.Number(result.Instability, 1);
        InstabilityBreakdown = Breakdown($"Base {MiningLabels.Number(result.BaseInstability, 1)}", heads, gadget, MiningStat.Instability);

        HasDifficulty = true;
        DifficultyText = MiningLabels.Difficulty(result.Difficulty);
        IsEasy = result.Difficulty == MiningDifficulty.Easy;
        IsMedium = result.Difficulty == MiningDifficulty.Medium;
        IsHard = result.Difficulty == MiningDifficulty.Hard;
        IsVeryHard = result.Difficulty == MiningDifficulty.VeryHard;
        IsImpossible = result.Difficulty == MiningDifficulty.Impossible;
        MinutesValue = result.Minutes is { } minutes ? MiningLabels.Number(minutes, minutes >= 10 ? 0 : 1) : "—";
        var effective = result.NetCharge + rock.Globals.DecayPerMass * mass;
        NetChargeValue = (result.NetCharge >= 0 ? "+" : "−") + MiningLabels.Number(Math.Abs(result.NetCharge)) + " /s";
        NetChargeBreakdown = $"Charge nette : {MiningLabels.Number(effective)} − {MiningLabels.Number(rock.Globals.DecayPerMass, 1)} × {MiningLabels.Mass(mass)}";
        (ScaleIndex, ScalePosition) = ScaleOf(result);
        DifficultyHint = result.Minutes is null
            ? "La charge nette est négative : la jauge ne se remplit pas."
            : "Temps pour remplir la jauge, lasers à 100 %";
    }

    [RelayCommand]
    private void CalculateMaxMass()
    {
        if (SelectedRock?.Rock is not { } rock || Parts.Count == 0)
        {
            return;
        }
        var heads = ActiveSetups();
        var gadget = SelectedGadget?.Gadget;
        var sample = new MiningRockSample(rock, Parts.Select(part => part.Percentage).ToList(), 1f);
        MaxMassValue = MiningLabels.Mass(MiningCalculator.MaxMass(sample, heads, gadget));
        HasMaxMass = true;

        var headsText = HeadsText();
        var caption = $"Pour ce rocher, cette composition, {headsText}{(gadget != null ? $" et le gadget {gadget.Name}" : " sans gadget")}.";
        if (gadget != null)
        {
            caption += $"\nSans gadget : {MiningLabels.Mass(MiningCalculator.MaxMass(sample, heads, null))} kg";
        }
        MaxMassCaption = caption;
    }

    /// <summary>« les têtes 1 et 2 », « la tête 1 », « aucune tête active ».</summary>
    private string HeadsText()
    {
        var indexes = ActiveHeadIndexes();
        return indexes.Count switch
        {
            0 => "aucune tête active",
            1 => $"la tête {indexes[0]}",
            _ => $"les têtes {string.Join(", ", indexes.Take(indexes.Count - 1))} et {indexes[^1]}",
        };
    }

    /// <summary>Numéros des têtes actives (montées et enclenchées).</summary>
    private List<string> ActiveHeadIndexes() =>
        Heads.Where(head => head.ToSetup(ActiveModulesOn) != null).Select(head => head.Index.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>« Base 72,9 % · ×0,70 Helix II · ×0,50 Sabir » : facteurs multiplicatifs de chaque tête active (modules compris) et du gadget.</summary>
    private static string Breakdown(string start, IReadOnlyList<MiningHeadSetup> heads, MiningModifier? gadget, MiningStat stat)
    {
        var parts = new List<string> { start };
        foreach (var head in heads)
        {
            var modifiers = head.Laser.Modifiers.Concat(MiningCalculator.EffectiveModules(head).SelectMany(m => m.Modifiers));
            var factor = MiningLabels.FactorOf(modifiers, stat);
            if (Math.Abs(factor - 1f) > 0.0001f)
            {
                parts.Add($"{MiningLabels.Factor(factor)} {head.Laser.Name}");
            }
        }
        if (gadget != null)
        {
            var factor = MiningLabels.FactorOf(gadget.Modifiers, stat);
            if (Math.Abs(factor - 1f) > 0.0001f)
            {
                parts.Add($"{MiningLabels.Factor(factor)} {gadget.Name}");
            }
        }
        return string.Join(" · ", parts);
    }

    /// <summary>« Helix II 4 680 (3 600 ×1,04 craft ×1,25) ».</summary>
    private static string PowerDetail(MiningHeadSetup head)
    {
        var power = MiningCalculator.FracturePower(head);
        var moduleFactor = MiningLabels.FactorOf(MiningCalculator.EffectiveModules(head).SelectMany(m => m.Modifiers), MiningStat.FracturePower);
        var detail = new List<string>();
        if (Math.Abs(head.CraftedPowerFactor - 1f) > 0.0001f)
        {
            detail.Add($"{MiningLabels.Factor(head.CraftedPowerFactor)} craft");
        }
        if (Math.Abs(moduleFactor - 1f) > 0.0001f)
        {
            detail.Add(MiningLabels.Factor(moduleFactor));
        }
        return detail.Count == 0
            ? $"{head.Laser.Name} {MiningLabels.Number(power)}"
            : $"{head.Laser.Name} {MiningLabels.Number(power)} ({MiningLabels.Number(head.Laser.FracturePower)} {string.Join(" ", detail)})";
    }

    /// <summary>
    /// Palier actif de l'échelle et position du repère, entre 0 et 1 : Impossible, Facile (0 à 2 min), Moyen (2 à 6), Difficile (6 à 10),
    /// Très difficile (10 min et plus, repère plafonné à 30 min). Les largeurs des paliers suivent la maquette (1, 2, 2, 2, 1,4).
    /// </summary>
    private static (int Index, double Position) ScaleOf(MiningRockResult result)
    {
        const double total = 8.4;
        if (result.Minutes is not { } minutes)
        {
            return (0, 0.5 / total);
        }
        var (index, start, from, to, width) = result.Difficulty switch
        {
            MiningDifficulty.Easy => (1, 1.0, 0.0, (double)MiningCalculator.EasyMinutes, 2.0),
            MiningDifficulty.Medium => (2, 3.0, (double)MiningCalculator.EasyMinutes, (double)MiningCalculator.MediumMinutes, 2.0),
            MiningDifficulty.Hard => (3, 5.0, (double)MiningCalculator.MediumMinutes, (double)MiningCalculator.HardMinutes, 2.0),
            _ => (4, 7.0, (double)MiningCalculator.HardMinutes, 30.0, 1.4),
        };
        var ratio = Math.Clamp((minutes - from) / (to - from), 0, 1);
        return (index, (start + ratio * width) / total);
    }
}
