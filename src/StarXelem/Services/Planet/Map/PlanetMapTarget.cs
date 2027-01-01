using StarXelem.Services.Planet.Points;

namespace StarXelem.Services.Planet.Map;

/// <summary>Élément choisi ou ciblé sur la carte : un amas, un lieu ou un point de l'utilisateur, avec sa position dans le repère de la planète (m).</summary>
public sealed record PlanetMapTarget(string Name, double X, double Y, double Z, PlanetMapCluster? Cluster, PlanetMapPlace? Place, PlanetUserPoint? UserPoint = null)
{
    public UnitVector Point => UnitVector.FromPosition(X, Y, Z);

    /// <summary>Même amas, même lieu ou même point, même s'il a été relu ou modifié entre-temps.</summary>
    public bool IsSame(PlanetMapTarget? other) =>
        other is not null && (Cluster is not null && other.Cluster is not null && PlanetMapCellKey.Of(Cluster) == PlanetMapCellKey.Of(other.Cluster)
                              || Place is not null && Place == other.Place
                              || UserPoint is not null && UserPoint.Id == other.UserPoint?.Id);
}
