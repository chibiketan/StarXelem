namespace StarXelem.Services.Planet.Map;

/// <summary>État du calcul d'un minerai.</summary>
public enum PlanetMineralStatus
{
    /// <summary>Calculé et enregistré.</summary>
    Done = 0,

    /// <summary>Le calcul a échoué ; les amas d'une version précédente restent.</summary>
    Failed = 1,

    /// <summary>Passé par l'utilisateur après un échec.</summary>
    Skipped = 2,
}

/// <summary>Dernier calcul d'un minerai.</summary>
/// <param name="Key">Clé du minerai (nom du fichier <c>.resource</c> : <c>savrilium</c>, <c>gold</c>…).</param>
/// <param name="GameVersion">Version du jeu du calcul.</param>
/// <param name="Clusters">Amas sans la règle de la roche nue.</param>
/// <param name="ClustersWithRule">Amas avec la règle.</param>
/// <param name="Rocks">Rochers sans la règle.</param>
/// <param name="Error">Message de l'échec.</param>
public sealed record PlanetMineralRecord(
    string Key,
    PlanetGameVersion GameVersion,
    PlanetMineralStatus Status,
    DateTime UpdatedUtc,
    int Clusters,
    int ClustersWithRule,
    long Rocks,
    string? Error);

/// <summary>Amas enregistré : les rochers d'une cellule gagnante.</summary>
/// <param name="X">Position dans le repère <c>nyx1</c>, en mètres.</param>
/// <param name="Rocks">Rochers sans la règle de la roche nue.</param>
/// <param name="RocksWithRule">Rochers gardés par la règle (0 : amas absent de la liste avec la règle).</param>
/// <param name="Models">Modèle de chaque rocher, sans la règle (<see cref="PlanetRockModel.Index"/>).</param>
/// <param name="ModelsWithRule">Modèle de chaque rocher gardé par la règle.</param>
public sealed record PlanetMapCluster(
    string Mineral,
    byte Face,
    int Cx,
    int Cy,
    double X,
    double Y,
    double Z,
    double Latitude,
    double Longitude,
    double Altitude,
    int Rocks,
    int RocksWithRule,
    double SlopeDeg,
    double DrawRatio,
    PlanetRockConfidence Confidence,
    IReadOnlyList<int> Models,
    IReadOnlyList<int> ModelsWithRule);

/// <summary>Lieu de la planète.</summary>
/// <param name="Kind">Réglage de carte (<c>Hub</c>, <c>General</c>…), ou vide sans fiche de navigation.</param>
/// <param name="X">Position dans le repère <c>nyx1</c>, en mètres.</param>
public sealed record PlanetMapPlace(string Name, string Kind, bool IsHub, double X, double Y, double Z);

/// <summary>Modèle de rocher minable.</summary>
/// <param name="Size">Taille du modèle, en mètres.</param>
/// <param name="RandomScaleMin">Échelle aléatoire minimale.</param>
public sealed record PlanetMapRockModel(int Index, string Name, double Size, double RandomScaleMin, double RandomScaleMax);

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

/// <summary>Ce qui entoure les amas dans la base de la carte, pour une version du jeu.</summary>
/// <param name="Radius">Rayon du terrain, en mètres.</param>
public sealed record PlanetMapContext(
    PlanetGameVersion Version,
    double Radius,
    PlanetFrame Frame,
    IReadOnlyList<PlanetMapPlace> Places,
    IReadOnlyList<PlanetMapRockModel> Models,
    IReadOnlyList<PlanetMapMineralInfo> MineralInfos);

/// <summary>
/// Base SQLite de la carte (<c>planets.db</c>) : amas calculés, lieux, repère et modèles de Nyx I. Elle est distincte de <c>database.db</c>,
/// que la reconstruction supprime : le calcul des rochers (plusieurs minutes) n'est refait que sur demande.
/// </summary>
public interface IPlanetMapStore
{
    /// <summary>Contenu de la base, sans les amas.</summary>
    Task<PlanetMapSummary> GetSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Remplace le rayon, les lieux, le repère, les modèles et les signatures.</summary>
    Task SaveContextAsync(PlanetMapContext context, CancellationToken cancellationToken = default);

    /// <summary>Remplace les amas du minerai et enregistre son calcul.</summary>
    Task SaveMineralAsync(PlanetMineralRecord record, IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default);

    /// <summary>Enregistre un échec ou un minerai passé, sans toucher à ses amas.</summary>
    Task MarkMineralAsync(PlanetMineralRecord record, CancellationToken cancellationToken = default);

    /// <summary>Amas d'un minerai.</summary>
    Task<IReadOnlyList<PlanetMapCluster>> GetClustersAsync(string mineral, CancellationToken cancellationToken = default);

    /// <summary>Nombre d'amas de chaque minerai retenus par le filtre (même règle que <see cref="PlanetClusterFilter.Matches"/>).</summary>
    Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default);
}
