namespace StarXelem.Services.Planet.Map;

/// <summary>Ce qui entoure les amas dans la base de la carte, pour une version du jeu.</summary>
/// <param name="Radius">Rayon du terrain, en mètres.</param>
public sealed record PlanetMapContext(
    PlanetGameVersion Version,
    double Radius,
    PlanetFrame Frame,
    IReadOnlyList<PlanetMapPlace> Places,
    IReadOnlyList<PlanetMapRockModel> Models,
    IReadOnlyList<PlanetMapMineralInfo> MineralInfos);
