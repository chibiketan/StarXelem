namespace StarXelem.Services.Planet;

/// <summary>Modèle de rocher d'une géologie, dans l'ordre du fichier <c>.geology</c>.</summary>
/// <param name="Index">Numéro global (géologies de <c>nyx1.ale</c> mises bout à bout) : il entre dans le hachage du choix du modèle.</param>
/// <param name="Rank">Rang dans <c>scatteredAssets</c>.</param>
public sealed record PlanetRockModel(int Index, int Geology, int Rank, PlanetGeoAsset Asset);
