using StarXelem.Models;

namespace StarXelem.Services;

/// <summary>
/// Partage les vaisseaux possédés entre l'écran Mon hangar, qui les charge ou les relit du cache, et l'écran Minage.
/// </summary>
public interface IOwnedShipService
{
    /// <summary>Dernière flotte publiée, ou null si les vaisseaux n'ont pas encore été chargés.</summary>
    OwnedFleet? Current { get; }

    /// <summary>Levé après chaque publication, sur le thread de l'appelant.</summary>
    event EventHandler? FleetChanged;

    /// <summary>Remplace la flotte courante.</summary>
    /// <param name="fleet">Nouvelle flotte.</param>
    void Publish(OwnedFleet fleet);

    /// <summary>Retire la flotte courante (vaisseaux d'un autre compte, par exemple).</summary>
    void Clear();
}
