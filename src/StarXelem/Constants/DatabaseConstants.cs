namespace StarXelem.Constants;

/// <summary>
/// Numéro de version du format/contenu de la base de données locale.
/// À incrémenter à chaque modification du schéma de la base ou de la façon dont les données sont chargées,
/// afin de déclencher une reconstruction automatique de la base chez les utilisateurs existants.
/// </summary>
public static class DatabaseConstants
{
    // 7 : ScItems.ContainedResourceRef (ressource contenue, pour relier l'inventaire aux coûts des blueprints).
    // 8 : qualité minimale des coûts « ressource » (seuls les coûts « objet » la lisaient).
    // 9 : table MineralSignatures (scan de signature radar).
    // 10 : table Resources remplie (clé CRC32C du GUID, nom du contenu des conteneurs) et ScItems.ContainerCapacityMicroScu.
    // 11 : tables du minage (éléments, compositions, rochers, têtes, modules, ports des vaisseaux, presets et lieux).
    // 12 : MiningLocations.StarMapChain (planète, lune ou point de Lagrange d'un lieu de minage, pour l'écran Minage).
    // 13 : MiningElements.RefinedResourceRef (ressource raffinée d'un minerai, pour ouvrir l'écran Minage depuis Blueprints).
    // 14 : MineralSignatures.Planet (seconde signature des rochers de Nyx I, pour le scan).
    public const int DatabaseVersion = 14;
}
