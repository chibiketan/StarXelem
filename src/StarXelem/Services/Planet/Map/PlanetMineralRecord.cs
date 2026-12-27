namespace StarXelem.Services.Planet.Map;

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
