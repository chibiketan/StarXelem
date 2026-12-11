using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Mining;

namespace StarXelem.ViewModels.Mining;

/// <summary>Tête active dans le titre d'une ligne du meilleur loadout : « Helix II », avec sa pastille Craft.</summary>
/// <param name="IsFirst">Première tête du titre : pas de « + » devant.</param>
public sealed record MiningBestHeadName(string Name, bool IsCrafted, bool IsFirst);

public enum MiningBestBadgeKind
{
    Neutral,
    Info,
    Success,
    Warning,
}

/// <summary>Pastille d'une ligne : changements, « Loadout affiché », « Manque 2 Rieger-C3 », « Vaisseau non possédé »…</summary>
public sealed record MiningBestBadge(string Text, MiningBestBadgeKind Kind)
{
    public bool IsInfo => Kind == MiningBestBadgeKind.Info;
    public bool IsSuccess => Kind == MiningBestBadgeKind.Success;
    public bool IsWarning => Kind == MiningBestBadgeKind.Warning;
}

/// <summary>
/// Ligne de l'onglet « Meilleur loadout » : un vaisseau possédé et son meilleur loadout (ou la raison de son absence), le loadout affiché, ou un
/// nouveau loadout.
/// </summary>
public sealed class MiningBestLoadoutRowViewModel
{
    /// <summary>Rang dans la section, « — » hors classement.</summary>
    public required string Rank { get; init; }

    /// <summary>Ligne du loadout affiché, mise en avant.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>« MOLE « Taupe » » pour un vaisseau possédé, « MOLE » pour un modèle.</summary>
    public required string ShipName { get; init; }

    /// <summary>Variantes du modèle, ou null.</summary>
    public string? ShipToolTip { get; init; }

    public IReadOnlyList<MiningBestHeadName> HeadNames { get; init; } = [];
    public bool HasHeadNames => HeadNames.Count > 0;

    /// <summary>« Têtes 1 et 2 · Rieger-C3 ×2, Focus III · gadget Sabir ».</summary>
    public string Detail { get; init; } = string.Empty;
    public bool HasDetail => Detail.Length > 0;

    public IReadOnlyList<MiningBestBadge> Badges { get; init; } = [];

    /// <summary>Changements à faire, quand il y en a plusieurs (un seul tient dans sa pastille).</summary>
    public IReadOnlyList<string> ChangeLines { get; init; } = [];
    public bool HasChangeLines => ChangeLines.Count > 0;
    public string ChangesText => string.Join(Environment.NewLine, ChangeLines.Select(line => "· " + line));

    /// <summary>Vrai si la ligne porte un loadout et ses valeurs ; faux pour un vaisseau sans recherche ou sans solution.</summary>
    public bool HasResult { get; init; }

    public string OperatorsText { get; init; } = string.Empty;
    public string MaxMassText { get; init; } = string.Empty;

    /// <summary>Valeur du critère (extraction ou instabilité), vide pour la masse max.</summary>
    public string CriterionText { get; init; } = string.Empty;

    /// <summary>Colonne du critère affichée (extraction ou instabilité).</summary>
    public bool HasCriterion { get; init; }

    /// <summary>Difficulté à la masse saisie, null sans masse.</summary>
    public MiningDifficulty? Difficulty { get; init; }
    public float? Minutes { get; init; }

    public bool HasDifficulty => HasResult && Difficulty != null;
    public bool HasNoDifficulty => HasResult && Difficulty == null;
    public string DifficultyText => Difficulty is { } difficulty ? MiningLabels.Difficulty(difficulty) : string.Empty;
    public bool IsEasy => Difficulty == MiningDifficulty.Easy;
    public bool IsMedium => Difficulty == MiningDifficulty.Medium;
    public bool IsHard => Difficulty == MiningDifficulty.Hard;
    public bool IsVeryHard => Difficulty == MiningDifficulty.VeryHard;
    public bool IsImpossible => Difficulty == MiningDifficulty.Impossible;
    public string MinutesText => Minutes is { } minutes ? MiningLabels.Minutes(minutes) : string.Empty;
    public bool HasMinutes => Minutes != null && Difficulty != MiningDifficulty.Impossible;

    /// <summary>« Charger dans l'écran », absent pour le loadout affiché et les lignes sans loadout.</summary>
    public IRelayCommand? LoadCommand { get; init; }
    public bool CanLoad => LoadCommand != null;
}
