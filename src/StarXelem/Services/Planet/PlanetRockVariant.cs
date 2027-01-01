namespace StarXelem.Services.Planet;

/// <summary>Variante du calcul, pour la confiance : décalage de l'affleurement et du sol, pas de la pente, tuile et poids de la couche intermédiaire.</summary>
/// <param name="SlopeStep">Demi-pas des différences centrées de la pente, en mètres ; <c>null</c> : mesure du jeu (<see cref="PlanetTerrain.GroundPoint"/>).</param>
/// <param name="MediumTileSize">Taille de tuile de la couche intermédiaire, en mètres (rayon / 2¹⁴ par défaut).</param>
/// <param name="MediumScale">Poids de la couche intermédiaire (0 : sans couche).</param>
public sealed record PlanetRockVariant(string Name, double AggregateOffset = 0, double SoilOffset = 0, double? SlopeStep = null, double? MediumTileSize = null,
    double MediumScale = 1)
{
    public static readonly PlanetRockVariant Reference = new("référence");

    /// <summary>Les 9 variantes de la confiance ; les 7 premières (affleurement, sol, pente) comptent pour la confiance moyenne.</summary>
    public static readonly IReadOnlyList<PlanetRockVariant> Sensitivity =
    [
        new("affleurement +0,04", AggregateOffset: .04), new("affleurement −0,04", AggregateOffset: -.04),
        new("affleurement +0,08", AggregateOffset: .08), new("affleurement −0,08", AggregateOffset: -.08),
        new("sol +0,2 m", SoilOffset: .2), new("sol −0,2 m", SoilOffset: -.2), new("pente 4 m", SlopeStep: 4),
        new("tuile 32 m", MediumTileSize: 32), new("sans couche", MediumScale: 0),
    ];
}
