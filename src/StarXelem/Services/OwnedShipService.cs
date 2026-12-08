using StarXelem.Models;

namespace StarXelem.Services;

/// <summary>
/// Implémentation en mémoire de <see cref="IOwnedShipService"/> : la flotte n'est pas conservée entre deux lancements (le cache de Mon hangar
/// s'en charge).
/// </summary>
public class OwnedShipService : IOwnedShipService
{
    private OwnedFleet? _current;

    /// <inheritdoc />
    public OwnedFleet? Current => Volatile.Read(ref _current);

    /// <inheritdoc />
    public event EventHandler? FleetChanged;

    /// <inheritdoc />
    public void Publish(OwnedFleet fleet)
    {
        Volatile.Write(ref _current, fleet);
        FleetChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Clear()
    {
        Volatile.Write(ref _current, null);
        FleetChanged?.Invoke(this, EventArgs.Empty);
    }
}
