namespace StarXelem.Services.Mining;

/// <summary>
/// Rassemble pour l'écran Minage le catalogue du p4k et les données du joueur : vaisseaux de minage possédés avec leur loadout (réel, sauvegardé
/// ou d'origine, craft compris) et équipements de minage possédés hors vaisseau. Suit les publications des écrans Mon hangar et Objets.
/// </summary>
public interface IMiningLoadoutProvider
{
    /// <summary>Dernier instantané : vide tant que ni les vaisseaux ni les objets ne sont chargés.</summary>
    MiningPlayerData Current { get; }

    /// <summary>Levé à chaque nouvel instantané, sur un thread quelconque.</summary>
    event EventHandler? Changed;

    /// <summary>Catalogue du minage, lu dans la base au premier appel puis conservé.</summary>
    Task<MiningCatalog> GetCatalogAsync(CancellationToken token = default);

    /// <summary>Oublie le catalogue (base reconstruite) et recalcule les données du joueur.</summary>
    void InvalidateCatalog();
}
