namespace StarXelem.Services.Planet.Map;

/// <summary>Amas dessiné sur la carte : position sur la sphère unité, couleur du minerai (ARGB), rochers prévus.</summary>
public sealed record PlanetMapMark(UnitVector Point, uint Color, int Rocks, PlanetMapCluster Cluster);
