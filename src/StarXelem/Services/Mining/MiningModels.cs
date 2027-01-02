namespace StarXelem.Services.Mining;

/// <summary>Paramètres globaux du minage, lus dans <c>MiningGlobalParams</c>.</summary>
public sealed record MiningGlobals(
    string Name,
    float PowerCapacityPerMass,
    float DecayPerMass,
    float ResistanceCurveFactor,
    float InstabilityCurveFactor,
    float DefaultVolume,
    float CScuPerVolume,
    float WasteDensity);

/// <summary>Élément minable : une ressource et ses caractéristiques au minage.</summary>
/// <param name="ResourceRef">Minerai brut extrait du rocher.</param>
/// <param name="RefinedResourceRef">Ressource raffinée du minerai, celle que demandent les blueprints.</param>
public sealed record MiningElement(
    string Id,
    string Name,
    string? ResourceRef,
    string ResourceName,
    float Density,
    float Resistance,
    float Instability,
    string? RefinedResourceRef = null);

/// <summary>Palier de la composition d'un rocher.</summary>
public sealed record MiningCompositionPart(
    int Order,
    MiningElement Element,
    float MinPercentage,
    float MaxPercentage,
    float Probability,
    float QualityScale)
{
    /// <summary>Qualité maximale du palier.</summary>
    public int MaxQuality => (int)Math.Round(1000 * QualityScale);
}

/// <summary>Rocher minable et sa composition.</summary>
public sealed record MiningRock(
    string Id,
    string TechnicalName,
    string Name,
    string MiningKind,
    string Placement,
    string Rarity,
    bool IsRcd,
    string CompositionName,
    int MinimumDistinctElements,
    IReadOnlyList<MiningCompositionPart> Parts,
    MiningGlobals Globals)
{
    /// <summary>Élément du premier palier : le minerai principal.</summary>
    public MiningElement? MainElement => Parts.Count > 0 ? Parts[0].Element : null;

    /// <summary>
    /// Rocher propre à Nyx I. Ses réglages de minage diffèrent du reste du jeu : à difficulté égale, sa masse est 7,25 fois plus faible.
    /// </summary>
    public bool IsNyx1 => MineralSignatureSelection.IsNyx1Rock(TechnicalName);
}

public enum MiningStat
{
    FracturePower,
    ExtractionPower,
    Resistance,
    Instability,
    OptimalWindowSize,
    OptimalChargeRate,
    OverchargeRate,
    ShatterDamage,
    ClusterFactor,
    InertFilter,
}

/// <summary>Modificateur d'une statistique : facteur multiplicatif (0,70 pour −30 %) ou valeur ajoutée.</summary>
public sealed record MiningStatModifier(MiningStat Stat, bool IsMultiplicative, float Value);

/// <summary>Tête de minage.</summary>
public sealed record MiningLaser(
    string Id,
    string TechnicalName,
    string Name,
    int Size,
    string RequiredTags,
    float FracturePower,
    float ExtractionPower,
    float OptimalRange,
    float MaxRange,
    float ThrottleMinimum,
    int ModuleSlots,
    int ModuleSlotSize,
    IReadOnlyList<MiningStatModifier> Modifiers);

/// <summary>Module (monté sur une tête) ou gadget (posé sur le rocher).</summary>
public sealed record MiningModifier(
    string Id,
    string TechnicalName,
    string Name,
    bool IsGadget,
    int Size,
    bool IsActive,
    int Charges,
    float? Duration,
    IReadOnlyList<MiningStatModifier> Modifiers);

/// <summary>Port de tête d'un vaisseau (tourelle, bras, nacelle) et son équipement d'origine.</summary>
public sealed record MiningShipPort(
    string ShipGuid,
    string MountPortPath,
    string MountName,
    string PortName,
    int Size,
    string PortTags,
    string? DefaultLaserId,
    IReadOnlyList<string> DefaultModuleIds)
{
    /// <summary>Une tête se monte si la taille est égale et si ses tags exigés figurent parmi ceux du port.</summary>
    public bool Accepts(MiningLaser laser)
    {
        if (laser.Size != Size)
        {
            return false;
        }
        var portTags = PortTags.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return laser.RequiredTags.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(tag => portTags.Contains(tag, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>Rocher d'un preset de minage en vaisseau et sa part.</summary>
/// <param name="ShareInGroup">Part parmi les rochers à miner en vaisseau du preset, entre 0 et 1.</param>
/// <param name="GlobalShare">Part parmi tout ce que le preset fait apparaître (tout le scannable), entre 0 et 1.</param>
public sealed record MiningPresetRock(string PresetId, string RockId, float ShareInGroup, float GlobalShare);

/// <summary>
/// Zone où un preset est placé : la planète ou la lune la plus proche dans la chaîne des conteneurs, sinon le premier lieu sous l'étoile
/// (point de Lagrange, station), sinon l'étoile.
/// </summary>
/// <param name="PresetName">Nom technique du preset (HPP_Nyx_KeegerBelt) : distingue deux presets placés dans la même zone.</param>
/// <param name="AreaId">GUID du lieu de la carte stellaire, ou null s'il n'est pas connu.</param>
/// <param name="SystemName">Nom de l'étoile du système (Stanton, Pyro…).</param>
/// <param name="Kind">Type du lieu dans la carte stellaire (Planet, Moon, Star…).</param>
/// <param name="LocationCount">Nombre de fournisseurs du preset dans cette zone.</param>
public sealed record MiningArea(string PresetId, string PresetName, string System, string SystemName, string? AreaId, string Name, string Kind, int LocationCount);

/// <summary>Données du minage lues dans la base.</summary>
/// <param name="ShipNames">Nom des vaisseaux visibles qui portent un port de tête, par GUID de classe normalisé.</param>
/// <param name="ShipTechnicalNames">Nom technique des mêmes vaisseaux (ARGO_MOLE_BTALA…), par GUID de classe normalisé.</param>
public sealed record MiningCatalog(
    IReadOnlyList<MiningRock> Rocks,
    IReadOnlyList<MiningLaser> Lasers,
    IReadOnlyList<MiningModifier> Modules,
    IReadOnlyList<MiningModifier> Gadgets,
    IReadOnlyList<MiningShipPort> ShipPorts,
    IReadOnlyList<MiningPresetRock> PresetRocks,
    IReadOnlyList<MiningArea> Areas,
    IReadOnlyDictionary<string, string> ShipNames,
    IReadOnlyDictionary<string, string> ShipTechnicalNames)
{
    public static MiningCatalog Empty { get; } = new([], [], [], [], [], [], [], new Dictionary<string, string>(), new Dictionary<string, string>());
}

/// <summary>Composition de référence d'un rocher, dans les plages du p4k.</summary>
public enum MiningReferenceComposition
{
    /// <summary>Milieu de chaque plage.</summary>
    Average,

    /// <summary>Éléments de résistance positive au maximum, de résistance négative au minimum.</summary>
    MostResistant,

    /// <summary>Éléments de résistance positive au minimum, de résistance négative au maximum.</summary>
    LeastResistant,
}

/// <summary>Tête active sur le rocher, avec ses modules.</summary>
/// <param name="Laser">La tête.</param>
/// <param name="Modules">Modules montés, passifs et actifs.</param>
/// <param name="ActiveModulesOn">Modules actifs enclenchés.</param>
/// <param name="CraftedPowerFactor">Facteur de puissance d'une tête craftée (<c>GPP_Weapon_Damage</c>), 1 sinon. Appliqué aux deux faisceaux.</param>
public sealed record MiningHeadSetup(
    MiningLaser Laser,
    IReadOnlyList<MiningModifier> Modules,
    bool ActiveModulesOn = true,
    float CraftedPowerFactor = 1f);

/// <summary>Rocher à briser : composition (pourcentage de chaque palier, dans l'ordre ; le reste est inerte) et masse.</summary>
public sealed record MiningRockSample(MiningRock Rock, IReadOnlyList<float> Percentages, float Mass);

public enum MiningDifficulty
{
    Easy,
    Medium,
    Hard,
    VeryHard,
    Impossible,
}

/// <summary>Résultat du calcul pour un rocher et un loadout.</summary>
/// <param name="BaseResistance">Résistance du rocher seul (scan simple), entre 0 et 1.</param>
/// <param name="Resistance">Résistance avec les modificateurs des têtes, des modules et du gadget, entre 0 et 1.</param>
/// <param name="BaseInstability">Instabilité du rocher seul.</param>
/// <param name="Instability">Instabilité avec les modificateurs.</param>
/// <param name="Volume">Volume du rocher : masse ÷ densité moyenne.</param>
/// <param name="Scu">Contenu du rocher, en SCU.</param>
/// <param name="FracturePower">Puissance de fracture totale des têtes actives.</param>
/// <param name="NetCharge">P(1 − R) − atténuation × m : brisable si positif.</param>
/// <param name="MaxMass">Masse au-delà de laquelle le rocher n'est plus brisable avec ce loadout.</param>
/// <param name="Minutes">Durée estimée du libellé, null si impossible.</param>
public sealed record MiningRockResult(
    float BaseResistance,
    float Resistance,
    float BaseInstability,
    float Instability,
    float Volume,
    float Scu,
    float FracturePower,
    float NetCharge,
    float MaxMass,
    float? Minutes,
    MiningDifficulty Difficulty)
{
    public bool IsBreakable => Difficulty != MiningDifficulty.Impossible;
}
