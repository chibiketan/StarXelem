using StarXelem.Services.Planet.Map;

namespace StarXelem.Services.Planet.Overlay;

/// <summary>Cible choisie sur la carte de Nyx I, partagée avec l'overlay.</summary>
public interface IPlanetTargetService
{
    PlanetMapTarget? Target { get; set; }
}

public sealed class PlanetTargetService : IPlanetTargetService
{
    public PlanetMapTarget? Target { get; set; }
}
