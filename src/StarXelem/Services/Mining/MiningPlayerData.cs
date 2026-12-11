using StarXelem.Models;

namespace StarXelem.Services.Mining;

/// <summary>Tête montée sur un vaisseau possédé, reliée au catalogue.</summary>
/// <param name="Port">Port de tête du catalogue (taille, tags, équipement d'origine), ou null si le chemin du loadout n'y figure pas.</param>
/// <param name="PortPath">Chemin des ports dans le loadout.</param>
/// <param name="Laser">Tête du catalogue, ou null si la classe montée n'y figure pas.</param>
/// <param name="DisplayName">Nom de la tête montée.</param>
/// <param name="Modules">Modules montés, reliés au catalogue.</param>
/// <param name="CraftedPowerFactor">Facteur <c>GPP_Weapon_Damage</c> d'une tête craftée, 1 sinon.</param>
public sealed record MiningMountedHead(
    MiningShipPort? Port,
    string PortPath,
    MiningLaser? Laser,
    string DisplayName,
    IReadOnlyList<MiningModifier> Modules,
    float CraftedPowerFactor);

/// <summary>Vaisseau de minage possédé et ses têtes montées.</summary>
/// <param name="Ship">Vaisseau.</param>
/// <param name="Name">Nom affiché : nom donné par le joueur, sinon nom du modèle.</param>
/// <param name="Ports">Ports de tête du modèle, d'après le catalogue.</param>
/// <param name="LoadoutSource">Provenance du loadout (réel, sauvegardé, d'origine), null tant qu'il n'est pas calculé.</param>
/// <param name="Heads">Têtes montées, null tant que le loadout n'est pas calculé.</param>
/// <param name="LoadoutError">Vrai si le calcul du loadout a échoué : seules les données du p4k sont alors utilisables.</param>
public sealed record MiningOwnedShip(
    SpaceshipModel Ship,
    string Name,
    IReadOnlyList<MiningShipPort> Ports,
    OwnedShipLoadoutSource? LoadoutSource,
    IReadOnlyList<MiningMountedHead>? Heads,
    bool LoadoutError = false)
{
    public bool IsLoadoutPending => Heads == null && !LoadoutError;
}

/// <summary>Tête, module ou gadget possédé hors vaisseau (inventaire, entrepôt…), relié au catalogue.</summary>
/// <param name="Laser">Tête, ou null pour un module ou un gadget.</param>
/// <param name="Modifier">Module ou gadget, ou null pour une tête.</param>
/// <param name="ItemId">Identifiant de l'objet dans l'inventaire du jeu.</param>
/// <param name="Count">Nombre d'éléments de la pile.</param>
/// <param name="Location">Emplacement, ou null tant qu'il n'est pas résolu.</param>
/// <param name="CraftedPowerFactor">Facteur <c>GPP_Weapon_Damage</c> d'une tête craftée, 1 sinon.</param>
public sealed record MiningOwnedItem(
    MiningLaser? Laser,
    MiningModifier? Modifier,
    ulong ItemId,
    int Count,
    ItemLocationDisplay? Location,
    float CraftedPowerFactor);

/// <summary>
/// Données du joueur utiles à l'écran Minage. Immuable : un nouvel instantané est publié à chaque changement.
/// </summary>
/// <param name="Ships">Vaisseaux de minage possédés, vide si les vaisseaux ne sont pas chargés.</param>
/// <param name="ShipsFetchedAt">Date de récupération des vaisseaux, null s'ils ne sont pas chargés.</param>
/// <param name="ShipsFromCache">Vrai si les vaisseaux ont été relus du cache.</param>
/// <param name="Items">Têtes, modules et gadgets possédés hors vaisseau, vide si les objets ne sont pas chargés.</param>
/// <param name="ItemsLoadedAt">Date du relevé des objets, null s'ils ne sont pas chargés.</param>
/// <param name="ItemsFromCache">Vrai si les objets ont été relus du cache.</param>
public sealed record MiningPlayerData(
    IReadOnlyList<MiningOwnedShip> Ships,
    DateTimeOffset? ShipsFetchedAt,
    bool ShipsFromCache,
    IReadOnlyList<MiningOwnedItem> Items,
    DateTime? ItemsLoadedAt,
    bool ItemsFromCache)
{
    public static MiningPlayerData Empty { get; } = new([], null, false, [], null, false);

    /// <summary>Vrai si les vaisseaux du joueur sont connus (chargés depuis le jeu ou relus du cache).</summary>
    public bool HasShips => ShipsFetchedAt != null;

    /// <summary>Vrai si les objets du joueur sont connus.</summary>
    public bool HasItems => ItemsLoadedAt != null;

    /// <summary>Vrai tant qu'un loadout de vaisseau est en cours de calcul.</summary>
    public bool AreLoadoutsPending => Ships.Any(ship => ship.IsLoadoutPending);
}
