namespace StarXelem.Services.Planet.Map;

/// <summary>Modèle de rocher minable.</summary>
/// <param name="Size">Taille du modèle, en mètres.</param>
/// <param name="RandomScaleMin">Échelle aléatoire minimale.</param>
public sealed record PlanetMapRockModel(int Index, string Name, double Size, double RandomScaleMin, double RandomScaleMax);
