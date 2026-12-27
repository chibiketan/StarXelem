namespace StarXelem.Services.Planet.Map;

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
