using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Mining;

namespace StarXelem.ViewModels.Mining;

/// <summary>Vaisseau proposé dans la liste du bloc Loadout : vaisseau possédé ou modèle du p4k.</summary>
/// <param name="Key">Identifiant stable : URN de l'entitlement ou GUID du modèle.</param>
/// <param name="Detail">Précision affichée après le nom (modèle d'un vaisseau renommé), ou null.</param>
public sealed record MiningShipOption(string Key, string Name, string? Detail, MiningOwnedShip? Owned, string? ModelGuid)
{
    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    /// <summary>« MOLE « Taupe » » pour un vaisseau renommé, sinon le nom du modèle.</summary>
    public string DisplayName => HasDetail ? $"{Detail} « {Name} »" : Name;
}

/// <summary>Rocher proposé dans la liste du bloc Rocher.</summary>
public sealed record MiningRockOption(MiningRock Rock)
{
    public string Name => Rock.Name;
    public string Detail => "· " + MiningLabels.RockDetail(Rock);
}

/// <summary>Gadget proposé (ou aucun), avec le nombre possédé.</summary>
public sealed record MiningGadgetOption(MiningModifier? Gadget, int OwnedCount)
{
    public string Name => Gadget?.Name ?? "Aucun gadget";
    public string Detail => OwnedCount > 0 ? $"· possédé ×{OwnedCount}" : string.Empty;
}

/// <summary>Ressource proposée dans « Où le trouver ».</summary>
public sealed record MiningResourceOption(string Key, string Name);

/// <summary>Palier de la composition du rocher : part saisie, bornée à la plage du p4k.</summary>
public sealed partial class MiningCompositionPartViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _updatingText;

    [ObservableProperty] private float _percentage;
    [ObservableProperty] private string _percentageText = string.Empty;
    [ObservableProperty] private string _contributionText = "—";

    public MiningCompositionPartViewModel(MiningCompositionPart part, float percentage, Action changed)
    {
        Part = part;
        _changed = changed;
        SetPercentage(percentage, notify: false);
    }

    public MiningCompositionPart Part { get; }
    public string ElementName => Part.Element.ResourceName;
    public string QualityText => Part.MaxQuality.ToString(CultureInfo.InvariantCulture);
    public bool IsTopQuality => Part.MaxQuality >= 1000;
    public string RangeText => $"{MiningLabels.Share(Part.MinPercentage)} – {MiningLabels.Share(Part.MaxPercentage)} %";
    public string ResistanceText => Part.Element.Resistance.ToString("0.00", MiningLabels.French);
    public string InstabilityText => MiningLabels.Number(Part.Element.Instability, Part.Element.Instability < 10 ? 2 : 0);

    /// <summary>Fixe la part, bornée à la plage du p4k, et réécrit le champ.</summary>
    public void SetPercentage(float value, bool notify = true)
    {
        Percentage = Math.Clamp(value, Part.MinPercentage, Part.MaxPercentage);
        _updatingText = true;
        PercentageText = MiningLabels.Share(Percentage);
        _updatingText = false;
        if (notify)
        {
            _changed();
        }
    }

    partial void OnPercentageTextChanged(string value)
    {
        if (_updatingText)
        {
            return;
        }
        // Le champ est validé à la perte du focus : une saisie hors plage est ramenée à la borne, une saisie illisible rétablit la valeur.
        var parsed = float.TryParse(value.Replace(',', '.').Replace("%", string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number);
        SetPercentage(parsed ? number : Percentage);
    }
}

/// <summary>
/// Ligne de « Où le trouver » : une zone et un rocher qui contient la ressource. Quand plusieurs presets sont placés dans la zone, leurs parts sont
/// affichées en plage, du minimum au maximum (décision du 2026-12-08).
/// </summary>
/// <param name="shares">Part parmi les rochers à miner en vaisseau, de chaque preset de la zone.</param>
/// <param name="globalShares">Part parmi tout le scannable, de chaque preset de la zone.</param>
/// <param name="presets">« HPP_Nyx_KeegerBelt (89 lieux) », un par preset, affichés dans l'infobulle.</param>
public sealed class MiningLocationRowViewModel(MiningRock rock, string name, string detail, IReadOnlyList<float> shares, IReadOnlyList<float> globalShares,
    float barRatio, IReadOnlyList<string> presets, Action<MiningRock> select)
{
    private readonly (string High, string? Low) _share = Range(shares.Min(), shares.Max(), 1);
    private readonly (string High, string? Low) _globalShare = Range(globalShares.Min(), globalShares.Max(), globalShares.Min() < 0.01f ? 2 : 1);

    public MiningRock Rock { get; } = rock;
    public string Name { get; } = name;
    public string Detail { get; } = detail;

    /// <summary>Part parmi les rochers : la borne haute, ou la seule valeur.</summary>
    public string ShareText => _share.High;
    /// <summary>Borne basse, affichée en dessous quand les presets fusionnés n'ont pas la même part.</summary>
    public string? ShareLowText => _share.Low;
    public bool HasShareRange => _share.Low != null;
    public string GlobalShareText => _globalShare.High;
    public string? GlobalShareLowText => _globalShare.Low;
    public bool HasGlobalShareRange => _globalShare.Low != null;
    public double BarRatio { get; } = barRatio;
    public string ToolTip { get; } = $"Charger le rocher {rock.Name} ({MiningLabels.RockDetail(rock)})" + Environment.NewLine
        + (presets.Count > 1 ? "Presets : " : "Preset ") + string.Join(", ", presets);
    public IRelayCommand SelectCommand { get; } = new RelayCommand(() => select(rock));

    /// <summary>Bornes haute et basse en %, sans borne basse quand les deux s'affichent pareil.</summary>
    private static (string High, string? Low) Range(float min, float max, int decimals)
    {
        var low = MiningLabels.Number(min * 100f, decimals) + " %";
        var high = MiningLabels.Number(max * 100f, decimals) + " %";
        return (high, low == high ? null : low);
    }
}

/// <summary>Ligne de l'onglet « Rochers brisables ».</summary>
public sealed class MiningBreakableRowViewModel
{
    public required MiningRock Rock { get; init; }
    public string Name => Rock.Name;
    public string Detail => "· " + MiningLabels.RockDetail(Rock);
    public required float BaseResistanceMin { get; init; }
    public required float BaseResistanceMax { get; init; }
    public required float ResistanceMin { get; init; }
    public required float ResistanceMax { get; init; }
    public required float MaxMassMin { get; init; }
    public required float MaxMassMax { get; init; }
    public required MiningDifficulty? Difficulty { get; init; }
    public required float? Minutes { get; init; }

    public string BaseResistanceText => Range(BaseResistanceMin, BaseResistanceMax, value => MiningLabels.Number(value * 100f, 1), " %");
    public string ResistanceText => Range(ResistanceMin, ResistanceMax, value => MiningLabels.Number(value * 100f, 1), " %");
    public string MaxMassText => Range(MaxMassMin, MaxMassMax, MiningLabels.Mass, string.Empty);
    public bool HasDifficulty => Difficulty != null;
    public string DifficultyText => Difficulty is { } difficulty ? MiningLabels.Difficulty(difficulty) : string.Empty;
    public bool IsEasy => Difficulty == MiningDifficulty.Easy;
    public bool IsMedium => Difficulty == MiningDifficulty.Medium;
    public bool IsHard => Difficulty == MiningDifficulty.Hard;
    public bool IsVeryHard => Difficulty == MiningDifficulty.VeryHard;
    public bool IsImpossible => Difficulty == MiningDifficulty.Impossible;
    public string MinutesText => Minutes is { } minutes ? MiningLabels.Minutes(minutes) : "—";

    private static string Range(float min, float max, Func<float, string> format, string unit)
    {
        var low = format(min);
        var high = format(max);
        return low == high ? low + unit : $"{low} – {high}{unit}";
    }
}
