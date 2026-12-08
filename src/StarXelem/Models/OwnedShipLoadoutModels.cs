namespace StarXelem.Models;

/// <summary>Provenance du loadout affiché pour un vaisseau possédé.</summary>
public enum OwnedShipLoadoutSource
{
    /// <summary>Objets réellement montés, lus sur le compte du joueur.</summary>
    Real,

    /// <summary>
    /// Dernier loadout sauvegardé à l'ASOP (snapshot CUSTOMIZED, sinon DEFAULT) : le vaisseau est livré mais absent de l'univers (détruit, rangé
    /// hors de portée). Les ports que le snapshot ne suit pas sont complétés par l'équipement d'origine.
    /// </summary>
    Saved,

    /// <summary>Équipement de série du Data.p4k : le vaisseau n'a pas été retrouvé dans l'univers.</summary>
    Origin
}

/// <summary>Valeur améliorée d'un objet crafté : nom localisé de la propriété et valeur prête à afficher (« +32,92 % »).</summary>
public record CraftedModifier(string Name, string ValueLabel);

/// <summary>Matériau utilisé pour crafter un objet, avec sa qualité (sur 1000).</summary>
public record CraftedMaterial(string Name, int Quality);

/// <summary>
/// Données de craft d'un objet (variable persistante « Crafting.PersistentItemData »). <paramref name="Factors"/> donne le facteur brut de
/// chaque propriété améliorée, par nom d'enregistrement (« GPP_Weapon_Damage » → 1,08).
/// </summary>
public record CraftedItemInfo(int Tier, IReadOnlyList<CraftedModifier> Modifiers, IReadOnlyList<CraftedMaterial> Materials,
    IReadOnlyDictionary<string, float>? Factors = null)
{
    /// <summary>Infobulle du marqueur « Craft » : valeurs améliorées, puis matériaux.</summary>
    public string Tooltip
    {
        get
        {
            var lines = new List<string> { "Objet crafté" };
            lines.AddRange(Modifiers.Count > 0
                ? Modifiers.Select(modifier => $"{modifier.Name} : {modifier.ValueLabel}")
                : ["Aucune valeur améliorée"]);
            if (Materials.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add("Matériaux :");
                lines.AddRange(Materials.Select(material => $"{material.Name} (qualité {material.Quality})"));
            }

            return string.Join('\n', lines);
        }
    }
}

/// <summary>Composant d'un vaisseau possédé, avec son écart éventuel par rapport au loadout d'origine.</summary>
public class OwnedShipComponentModel : P4kShipComponentModel
{
    /// <summary>Données de craft, ou <c>null</c> si l'objet n'est pas crafté.</summary>
    public CraftedItemInfo? Crafted { get; init; }

    public bool IsCrafted => Crafted != null;

    /// <summary>Composant loué ou bricked (loadout réel uniquement), sinon <c>null</c>.</summary>
    public ItemOwnership? Ownership { get; init; }

    public bool HasOwnershipBadge => Ownership != null;

    /// <summary>Vrai si le composant diffère de celui d'origine sur ce port.</summary>
    public bool IsModified { get; init; }

    /// <summary>Vrai si le port est vide alors qu'il est équipé d'origine.</summary>
    public bool IsRemoved { get; init; }

    /// <summary>Composant d'origine sur ce port, pour l'infobulle d'un composant modifié.</summary>
    public string? OriginName { get; init; }

    /// <summary>Infobulle : port et, pour un composant modifié, composant d'origine.</summary>
    public string Tooltip => IsModified && OriginName != null ? $"{PortName}\nD'origine : {OriginName}" : PortName;
}

/// <summary>Groupe de composants d'un même type, affiché dans une carte.</summary>
public record OwnedShipComponentSection(string Title, IReadOnlyList<OwnedShipComponentModel> Components)
{
    /// <summary>Vrai si au moins un composant de la carte diffère de l'origine.</summary>
    public bool HasModified => Components.Any(component => component.IsModified);
}

/// <summary>Ligne du tableau « Armes et missiles » : une arme, ou un lanceur avec ses missiles, sur un point d'emport.</summary>
public class OwnedShipWeaponRow
{
    /// <summary>Nom du point d'emport de premier niveau (port du vaisseau).</summary>
    public required string HardpointName { get; init; }

    /// <summary>Nom technique du point d'emport de premier niveau.</summary>
    public required string PortName { get; init; }

    /// <summary>Nom de l'arme, du lanceur ou du missile.</summary>
    public required string EquipmentName { get; init; }

    /// <summary>Supports intermédiaires (tourelle, support d'arme…), ou <c>null</c> si l'équipement est monté directement.</summary>
    public string? MountLabel { get; init; }

    public int Size { get; init; }

    /// <summary>Type d'arme, ou contenu d'un lanceur (« 4 × Arrester III »).</summary>
    public string? TypeLabel { get; init; }

    public float? AlphaDamage { get; init; }

    /// <summary>Dégâts par type, cadence et DPS (valeurs craft comprises), ou <c>null</c> pour un lanceur, un missile ou un port vide.</summary>
    public WeaponDamageDisplay? Damage { get; init; }

    public bool HasDamage => Damage != null;

    /// <summary>Dégâts par tir affichés : améliorés si l'arme est craftée.</summary>
    public string AlphaLabel => Damage?.AlphaLabel ?? DamageLabel;

    public string DpsLabel => Damage?.DpsLabel ?? "—";

    /// <summary>Infobulle des colonnes de dégâts : détail par type et cadence.</summary>
    public string? DamageTooltip => Damage?.Tooltip;

    /// <summary>Vrai pour un missile, une bombe ou leur lanceur.</summary>
    public bool IsMissile { get; init; }

    public bool IsModified { get; init; }

    /// <summary>Vrai si le point d'emport est vide alors qu'il est équipé d'origine.</summary>
    public bool IsRemoved { get; init; }

    /// <summary>Équipement d'origine sur ce port, pour l'infobulle d'une ligne modifiée.</summary>
    public string? OriginName { get; init; }

    /// <summary>Données de craft de l'équipement, ou <c>null</c> s'il n'est pas crafté.</summary>
    public CraftedItemInfo? Crafted { get; init; }

    public bool IsCrafted => Crafted != null;

    /// <summary>Équipement loué ou bricked (loadout réel uniquement), sinon <c>null</c>.</summary>
    public ItemOwnership? Ownership { get; init; }

    public bool HasOwnershipBadge => Ownership != null;

    public bool HasMount => !string.IsNullOrEmpty(MountLabel);
    public string SizeLabel => Size > 0 ? $"S{Size}" : "—";
    public string TypeDisplay => string.IsNullOrEmpty(TypeLabel) ? "—" : TypeLabel;
    public string DamageLabel => AlphaDamage is > 0 ? DisplayNumber.N1(AlphaDamage.Value) : "—";
    public string Tooltip => IsModified && OriginName != null ? $"{PortName}\nD'origine : {OriginName}" : PortName;
}

/// <summary>Peinture d'un vaisseau possédé, avec celle d'origine (souvent aucune : la peinture de série n'est pas toujours dans le loadout).</summary>
public record OwnedShipPaintModel(string Name, string PortName, string? OriginName)
{
    /// <summary>Infobulle : port et, si elle diffère, peinture d'origine.</summary>
    public string Tooltip => OriginName != null && OriginName != Name ? $"{PortName}\nD'origine : {OriginName}" : PortName;
}

/// <summary>
/// Tête de minage montée sur un vaisseau possédé, pour l'écran Minage.
/// </summary>
/// <param name="PortPath">Ports depuis le vaisseau jusqu'à la tête, séparés par « / » (même forme que <c>MiningShipPorts</c> : support puis port de tête).</param>
/// <param name="ClassCrc">CRC32C du GUID de la classe de la tête.</param>
/// <param name="DisplayName">Nom de la tête.</param>
/// <param name="ModuleClassCrcs">CRC32C des classes des modules montés sur la tête.</param>
/// <param name="Crafted">Données de craft de la tête, ou null.</param>
public record OwnedMiningHead(string PortPath, uint ClassCrc, string DisplayName, IReadOnlyList<uint> ModuleClassCrcs, CraftedItemInfo? Crafted);

/// <summary>Loadout d'un vaisseau possédé, prêt à afficher.</summary>
public class OwnedShipLoadoutModel
{
    public required OwnedShipLoadoutSource Source { get; init; }

    /// <summary>Peinture montée, ou <c>null</c> si le loadout n'en contient aucune.</summary>
    public OwnedShipPaintModel? Paint { get; init; }

    /// <summary>Vaisseau loué ou bricked (loadout réel uniquement), sinon <c>null</c>.</summary>
    public ItemOwnership? ShipOwnership { get; set; }
    public required IReadOnlyList<OwnedShipComponentSection> ComponentSections { get; init; }
    public required IReadOnlyList<OwnedShipWeaponRow> Weapons { get; init; }

    /// <summary>Têtes de minage montées, avec leurs modules (vide pour un vaisseau qui n'en porte pas).</summary>
    public IReadOnlyList<OwnedMiningHead> MiningHeads { get; init; } = [];

    /// <summary>
    /// Date de récupération du loadout sauvegardé quand il a été relu du cache faute de réponse du jeu, ou <c>null</c> s'il vient du jeu.
    /// </summary>
    public DateTimeOffset? CachedAt { get; init; }

    /// <summary>Nombre de composants montés (hors ports vides).</summary>
    public int ComponentCount => ComponentSections.Sum(section => section.Components.Count(component => !component.IsRemoved));

    /// <summary>Nombre d'armes montées.</summary>
    public int WeaponCount => Weapons.Count(row => !row.IsMissile && !row.IsRemoved);

    /// <summary>Nombre de lignes de missiles ou bombes.</summary>
    public int MissileCount => Weapons.Count(row => row.IsMissile && !row.IsRemoved);

    /// <summary>Nombre d'écarts avec le loadout d'origine (toujours 0 pour un loadout d'origine).</summary>
    public int ModifiedCount => ComponentSections.Sum(section => section.Components.Count(component => component.IsModified))
                                + Weapons.Count(row => row.IsModified);

    public static OwnedShipLoadoutModel Empty(OwnedShipLoadoutSource source) => new()
    {
        Source = source,
        ComponentSections = [],
        Weapons = []
    };
}
