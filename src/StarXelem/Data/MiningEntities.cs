using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StarXelem.Data;

/*
 * Tables de l'écran Minage, remplies par la phase « Minage » de la reconstruction.
 * Les identifiants sont les GUID des enregistrements du DataCore (RecordId), comme dans les autres tables.
 * Formules : voir Documents/2026-12-08-ecran-minage-etape0-donnees.md.
 */

/// <summary>Paramètres globaux du minage (<c>MiningGlobalParams</c> : vaisseau, véhicule, à pied).</summary>
public class MiningGlobalParamsEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    /// <summary>Nom court de l'enregistrement (MiningGlobalParamsShip…).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Capacité de la jauge de charge par unité de masse (10 pour les vaisseaux).</summary>
    public float PowerCapacityPerMass { get; set; }

    /// <summary>Atténuation par unité de masse (0,2 pour les vaisseaux) : brisable si P(1 − R) &gt; DecayPerMass × m.</summary>
    public float DecayPerMass { get; set; }

    /// <summary>Exposant de la résistance d'un palier : (p/100)^ResistanceCurveFactor × résistance de l'élément.</summary>
    public float ResistanceCurveFactor { get; set; }

    /// <summary>Exposant de l'instabilité d'un palier.</summary>
    public float InstabilityCurveFactor { get; set; }

    /// <summary>Volume de référence de l'instabilité : I = Σ … × V ÷ DefaultVolume.</summary>
    public float DefaultVolume { get; set; }

    /// <summary>Centièmes de SCU par unité de volume : SCU = V × CScuPerVolume ÷ 100.</summary>
    public float CScuPerVolume { get; set; }

    public float OptimalWindowSize { get; set; }
    public float OptimalWindowFactor { get; set; }
    public float OptimalWindowThinnessCurveFactor { get; set; }
    public float OptimalWindowMaxSize { get; set; }

    /// <summary>Ressource des matériaux inertes (<c>wasteResourceType</c>).</summary>
    public string? WasteResourceRef { get; set; }

    /// <summary>Densité des inertes, en g/cm³ (1).</summary>
    public float WasteDensity { get; set; }
}

/// <summary>Élément minable (<c>MineableElement</c>) : une ressource et ses caractéristiques au minage.</summary>
public class MiningElementEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>GUID du <c>ResourceType</c> extrait : le minerai brut (Ore_Savrilium), pas la ressource demandée par les blueprints.</summary>
    public string? ResourceRef { get; set; }

    /// <summary>
    /// GUID du <c>ResourceType</c> raffiné (<c>refinedVersion</c> du minerai) : même référence que <c>BlueprintRecipeCosts.ResourceRef</c>.
    /// </summary>
    public string? RefinedResourceRef { get; set; }

    public string ResourceName { get; set; } = string.Empty;

    /// <summary>Densité de la ressource, en g/cm³ : les pourcentages d'une composition sont des fractions de volume.</summary>
    public float Density { get; set; }

    public float Resistance { get; set; }
    public float Instability { get; set; }
    public float OptimalWindowMidpoint { get; set; }
    public float OptimalWindowMidpointRandomness { get; set; }
    public float OptimalWindowThinness { get; set; }
    public float ExplosionMultiplier { get; set; }
    public float ClusterFactor { get; set; }
}

/// <summary>Composition d'un rocher (<c>MineableComposition</c>) : la liste ordonnée de ses paliers.</summary>
public class MiningCompositionEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Nom du gisement affiché au scan.</summary>
    public string DepositName { get; set; } = string.Empty;

    public int MinimumDistinctElements { get; set; }

    public virtual ICollection<MiningCompositionPartEntity> Parts { get; set; } = new List<MiningCompositionPartEntity>();
}

/// <summary>Palier d'une composition (<c>MineableCompositionPart</c>). L'ordre compte pour les résistances négatives.</summary>
public class MiningCompositionPartEntity
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string CompositionId { get; set; } = string.Empty;

    [ForeignKey(nameof(CompositionId))]
    public virtual MiningCompositionEntity? Composition { get; set; }

    /// <summary>Rang du palier dans la composition, à partir de 0.</summary>
    public int Order { get; set; }

    [Required]
    public string ElementId { get; set; } = string.Empty;

    [ForeignKey(nameof(ElementId))]
    public virtual MiningElementEntity? Element { get; set; }

    public float MinPercentage { get; set; }
    public float MaxPercentage { get; set; }
    public float Probability { get; set; }
    public float CurveExponent { get; set; }

    /// <summary>Qualité maximale du palier = 1000 × QualityScale.</summary>
    public float QualityScale { get; set; }
}

/// <summary>Rocher minable : entité <c>MineableRock_*</c> portant un <c>MineableParams</c>.</summary>
public class MiningRockEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string TechnicalName { get; set; } = string.Empty;

    public string LocalizedName { get; set; } = string.Empty;

    [Required]
    public string CompositionId { get; set; } = string.Empty;

    [ForeignKey(nameof(CompositionId))]
    public virtual MiningCompositionEntity? Composition { get; set; }

    public string? GlobalParamsId { get; set; }

    [ForeignKey(nameof(GlobalParamsId))]
    public virtual MiningGlobalParamsEntity? GlobalParams { get; set; }

    /// <summary>Minage concerné, d'après les paramètres globaux : Ship, GroundVehicle, Fps ou Other.</summary>
    public string MiningKind { get; set; } = string.Empty;

    /// <summary>Élément du premier palier : le minerai principal.</summary>
    public string? MainElementId { get; set; }

    /// <summary>Asteroid ou Surface, d'après le nom technique (vide si absent).</summary>
    public string Placement { get; set; } = string.Empty;

    /// <summary>Common, Uncommon, Rare, Epic, Legendary… d'après le nom technique (vide si absent).</summary>
    public string Rarity { get; set; } = string.Empty;

    /// <summary>Variante RCD (_rcd, _rcd_large, _rcd_small).</summary>
    public bool IsRcd { get; set; }
}

/// <summary>Tête de minage (objet <c>WeaponMining</c>).</summary>
public class MiningLaserEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string TechnicalName { get; set; } = string.Empty;
    public string LocalizedName { get; set; } = string.Empty;
    public int Size { get; set; }
    public int Grade { get; set; }

    /// <summary>Tags exigés du port (<c>RequiredTags</c>, séparés par des espaces) : DRAK_Golem, GAMA_Hyun…</summary>
    public string RequiredTags { get; set; } = string.Empty;

    /// <summary>Puissance de fracture : <c>DamageEnergy</c> du faisceau ElectricArc.</summary>
    public float FracturePower { get; set; }
    public float FractureOptimalRange { get; set; }
    public float FractureMaxRange { get; set; }

    /// <summary>Puissance d'extraction : faisceau tracteur.</summary>
    public float ExtractionPower { get; set; }
    public float ExtractionOptimalRange { get; set; }
    public float ExtractionMaxRange { get; set; }

    /// <summary>Puissance minimale, en fraction de la puissance (0,2).</summary>
    public float ThrottleMinimum { get; set; }

    /// <summary>Nombre d'emplacements de module.</summary>
    public int ModuleSlots { get; set; }

    /// <summary>Taille des emplacements de module.</summary>
    public int ModuleSlotSize { get; set; }
}

/// <summary>Module ou gadget de minage.</summary>
public class MiningModifierEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string TechnicalName { get; set; } = string.Empty;
    public string LocalizedName { get; set; } = string.Empty;

    /// <summary>Module (se monte sur une tête) ou Gadget (se pose sur le rocher).</summary>
    public string Kind { get; set; } = string.Empty;

    public int Size { get; set; }

    /// <summary>Module actif (<c>ActivateOnDemand</c>) ou passif (<c>ActivateOnAttach</c>).</summary>
    public bool IsActive { get; set; }

    public int Charges { get; set; }

    /// <summary>Durée d'effet d'un module actif, en secondes.</summary>
    public float? Duration { get; set; }
}

/// <summary>
/// Modificateur d'une statistique, porté par une tête, un module ou un gadget (<see cref="OwnerRecordId"/>).
/// </summary>
public class MiningStatModifierEntity
{
    [Key]
    public int Id { get; set; }

    /// <summary>RecordId de la tête, du module ou du gadget.</summary>
    [Required]
    public string OwnerRecordId { get; set; } = string.Empty;

    /// <summary>
    /// Statistique : FracturePower, ExtractionPower, Resistance, Instability, OptimalWindowSize, OptimalChargeRate, OverchargeRate,
    /// ShatterDamage, ClusterFactor, InertFilter.
    /// </summary>
    public string Stat { get; set; } = string.Empty;

    /// <summary>Multiply : <see cref="Value"/> est le facteur (0,70 pour −30 %). Add : <see cref="Value"/> s'ajoute.</summary>
    public string Operation { get; set; } = string.Empty;

    public float Value { get; set; }
}

/// <summary>Port de tête de minage d'un vaisseau, sur la tourelle ou la nacelle de son loadout par défaut.</summary>
public class MiningShipPortEntity
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string ShipGuid { get; set; } = string.Empty;

    [ForeignKey(nameof(ShipGuid))]
    public virtual ShipEntity? Ship { get; set; }

    /// <summary>Chemin des ports depuis le vaisseau jusqu'au support (« hardpoint_mining_turret_front »…).</summary>
    public string MountPortPath { get; set; } = string.Empty;

    /// <summary>Objet qui porte le port de tête (tourelle, nacelle).</summary>
    public string? MountRecordId { get; set; }
    public string MountName { get; set; } = string.Empty;

    /// <summary>Nom du port de tête sur le support.</summary>
    public string PortName { get; set; } = string.Empty;

    public int Size { get; set; }

    /// <summary>Tags du port (séparés par des espaces) : une tête s'y monte si ses <c>RequiredTags</c> en font partie.</summary>
    public string PortTags { get; set; } = string.Empty;

    /// <summary>Tête d'origine.</summary>
    public string? DefaultLaserId { get; set; }

    /// <summary>Modules d'origine de la tête (RecordId séparés par des virgules).</summary>
    public string DefaultModuleIds { get; set; } = string.Empty;
}

/// <summary>Preset de fournisseur de ressources (<c>HarvestableProviderPreset</c>, hpp_*), limité à ceux qui contiennent des rochers.</summary>
public class MiningPresetEntity
{
    [Key]
    public string RecordId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Somme des probabilités de tous les groupes du preset (rochers, épaves…).</summary>
    public float TotalGroupProbability { get; set; }

    public virtual ICollection<MiningPresetRockEntity> Rocks { get; set; } = new List<MiningPresetRockEntity>();
}

/// <summary>Rocher d'un preset, avec ses probabilités.</summary>
public class MiningPresetRockEntity
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string PresetId { get; set; } = string.Empty;

    [ForeignKey(nameof(PresetId))]
    public virtual MiningPresetEntity? Preset { get; set; }

    [Required]
    public string RockId { get; set; } = string.Empty;

    [ForeignKey(nameof(RockId))]
    public virtual MiningRockEntity? Rock { get; set; }

    /// <summary>Groupe du preset (SpaceShip_Mineables, GroundVehicle_Mineables…).</summary>
    public string GroupName { get; set; } = string.Empty;

    public float GroupProbability { get; set; }
    public float RelativeProbability { get; set; }

    /// <summary>Part du rocher dans son groupe : RelativeProbability ÷ somme du groupe.</summary>
    public float ShareInGroup { get; set; }

    /// <summary>Part parmi tout ce que le preset fait apparaître : GroupProbability ÷ TotalGroupProbability × ShareInGroup.</summary>
    public float GlobalShare { get; set; }
}

/// <summary>Fournisseur placé dans un système (conteneurs d'objets du p4k), avec sa position absolue.</summary>
public class MiningLocationEntity
{
    [Key]
    public int Id { get; set; }

    public string System { get; set; } = string.Empty;

    /// <summary>Lieu nommé le plus proche (<c>Locations.CigGuid</c>), ou null.</summary>
    public string? StarMapObjectId { get; set; }

    /// <summary>
    /// Lieux nommés (<c>Locations.CigGuid</c>) portés par la chaîne des conteneurs, de l'étoile au plus proche, séparés par « / ». Donne la planète,
    /// la lune ou le point de Lagrange d'un lieu dont la carte stellaire ne connaît que l'étoile (bases de minage, astéroïdes privés).
    /// </summary>
    public string StarMapChain { get; set; } = string.Empty;

    /// <summary>Chaîne des conteneurs depuis la racine du système.</summary>
    public string ContainerPath { get; set; } = string.Empty;

    public string EntityName { get; set; } = string.Empty;

    [Required]
    public string PresetId { get; set; } = string.Empty;

    [ForeignKey(nameof(PresetId))]
    public virtual MiningPresetEntity? Preset { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
}
