namespace StarXelem.Services.Planet.Map;

/// <summary>Contenu de la base de la carte, sans les amas.</summary>
/// <param name="ContextVersion">Version du jeu des lieux, du repère et des modèles.</param>
/// <param name="Radius">Rayon du terrain, en mètres (0 si inconnu).</param>
public sealed record PlanetMapSummary(
    IReadOnlyList<PlanetMineralRecord> Minerals,
    PlanetGameVersion? ContextVersion,
    double Radius,
    PlanetFrame? Frame,
    IReadOnlyList<PlanetMapPlace> Places,
    IReadOnlyList<PlanetMapRockModel> Models,
    IReadOnlyList<PlanetMapMineralInfo> MineralInfos)
{
    public static PlanetMapSummary Empty { get; } = new([], null, 0, null, [], [], []);

    /// <summary>Minerais qu'il n'y a plus à calculer pour cette version du jeu : finis, ou passés par l'utilisateur après un échec.</summary>
    public IReadOnlySet<string> FinishedMinerals(PlanetGameVersion? version) =>
        Minerals.Where(m => m.GameVersion.Key == version?.Key && m.Status is PlanetMineralStatus.Done or PlanetMineralStatus.Skipped)
            .Select(m => m.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
