namespace StarXelem.Services.Planet.Map;

/// <summary>Cible de l'écran carte : un amas ou un lieu, avec sa position dans le repère de la planète (m).</summary>
public sealed record PlanetMapTarget(string Name, double X, double Y, double Z, PlanetMapCluster? Cluster, PlanetMapPlace? Place)
{
    public UnitVector Point => UnitVector.FromPosition(X, Y, Z);
}
