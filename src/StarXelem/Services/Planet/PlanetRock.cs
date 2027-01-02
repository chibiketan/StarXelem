namespace StarXelem.Services.Planet;

/// <summary>Rocher minable placé dans une cellule gagnante.</summary>
/// <param name="U">Position sur la face du cube, en mètres.</param>
/// <param name="Altitude">Altitude du sol au point, en mètres.</param>
/// <param name="Model">Numéro global du modèle (<see cref="PlanetRockModel.Index"/>).</param>
/// <param name="Level">Niveau du point (3 à 6 pour le savrilium).</param>
/// <param name="Aggregate">Affleurement corrigé par la couche intermédiaire.</param>
/// <param name="Soil">Épaisseur de sol corrigée, en mètres.</param>
/// <param name="Weight">Poids du modèle choisi (demi-précision).</param>
/// <param name="DrawRatio">Tirage de la cellule divisé par son seuil (0 à 1 : plus il est petit, plus la cellule est sûre).</param>
/// <param name="KeepDraw">Tirage de conservation du rocher (<c>U(s·0x30 + 0x8b7)</c>) : le rocher existe s'il est sous <paramref name="Weight"/>.</param>
/// <param name="Seed">Graine du point, d'où le jeu tire l'échelle du rocher (<see cref="PlanetRockScale"/>).</param>
/// <param name="BareRock">Classe de la règle de la roche nue (−1 : pas testée ; 0 à 2 : roche ; 3 : sol).</param>
/// <param name="WithoutRule">Présent dans la liste calculée sans la règle de la roche nue.</param>
/// <param name="WithRule">Présent dans la liste calculée avec la règle.</param>
public readonly record struct PlanetRock(
    byte Face, int Cx, int Cy, double U, double V, double Altitude, int Model, byte Level, double Aggregate, double Soil, double SlopeDeg,
    byte Geology, double Weight, double DrawRatio, double KeepDraw, uint Seed, sbyte BareRock, bool WithoutRule, bool WithRule);
