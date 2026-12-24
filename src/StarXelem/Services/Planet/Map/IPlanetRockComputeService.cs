namespace StarXelem.Services.Planet.Map;

/// <summary>Avancement du calcul des rochers.</summary>
/// <param name="Done">Minerais finis pour la version en cours, calculs précédents compris.</param>
/// <param name="Total">Nombre de minerais de la planète.</param>
/// <param name="Current">Minerai en cours, ou null pendant la préparation.</param>
/// <param name="Elapsed">Temps écoulé depuis le lancement.</param>
/// <param name="Remaining">Temps restant estimé.</param>
/// <param name="DoneKeys">Minerais finis pendant ce calcul, dans l'ordre.</param>
public sealed record PlanetComputeProgress(int Done, int Total, string? Current, TimeSpan Elapsed, TimeSpan Remaining, IReadOnlyList<string> DoneKeys);

/// <summary>Échec du calcul d'un minerai.</summary>
/// <param name="Mineral">Clé du minerai, vide si la préparation a échoué.</param>
/// <param name="GameVersion">Version du jeu calculée : l'échec ne dit rien des autres.</param>
public sealed record PlanetComputeFailure(string Mineral, string Message, PlanetGameVersion? GameVersion);

/// <summary>
/// Calcul des rochers de Nyx I dans l'application, en tâche de fond : chaque minerai fini est enregistré dans <see cref="IPlanetMapStore"/>.
/// Un calcul arrêté reprend au premier minerai non fini pour la version du jeu chargée ; il ne repart jamais seul.
/// </summary>
public interface IPlanetRockComputeService
{
    bool IsRunning { get; }

    /// <summary>Arrêt demandé, pas encore effectif.</summary>
    bool IsStopping { get; }

    /// <summary>Avancement du calcul en cours ou du dernier calcul.</summary>
    PlanetComputeProgress? Progress { get; }

    /// <summary>Échec du dernier calcul, ou null.</summary>
    PlanetComputeFailure? LastFailure { get; }

    /// <summary>Changement d'état ou d'avancement. Levé hors du fil de l'interface.</summary>
    event EventHandler? StateChanged;

    /// <summary>Un minerai vient d'être enregistré (sa clé). Levé hors du fil de l'interface.</summary>
    event EventHandler<string>? MineralSaved;

    /// <summary>Lance le calcul des minerais non finis (de tous si <paramref name="recomputeAll"/>). Faux si un calcul tourne déjà.</summary>
    bool Start(bool recomputeAll = false);

    /// <summary>Demande l'arrêt : les minerais finis restent enregistrés.</summary>
    void Stop();

    /// <summary>Marque le minerai en échec comme passé, puis relance le calcul.</summary>
    Task SkipAndContinueAsync(string mineral);
}
