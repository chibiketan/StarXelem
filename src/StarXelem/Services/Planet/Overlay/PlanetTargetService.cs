using StarXelem.Services.Planet.Map;

namespace StarXelem.Services.Planet.Overlay;

/// <summary>Cible choisie sur la carte de Nyx I, partagée avec l'overlay.</summary>
public interface IPlanetTargetService
{
    PlanetMapTarget? Target { get; set; }

    event EventHandler? TargetChanged;
}

public sealed class PlanetTargetService : IPlanetTargetService
{
    private PlanetMapTarget? _target;

    public PlanetMapTarget? Target
    {
        get => _target;
        set
        {
            if (Equals(_target, value))
            {
                return;
            }
            _target = value;
            TargetChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? TargetChanged;
}
