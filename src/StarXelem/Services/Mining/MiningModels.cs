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
public sealed record MiningElement(
    string Id,
    string Name,
    string? ResourceRef,
    string ResourceName,
    float Density,
    float Resistance,
    float Instability);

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

/// <summary>Données du minage lues dans la base.</summary>
public sealed record MiningCatalog(
    IReadOnlyList<MiningRock> Rocks,
    IReadOnlyList<MiningLaser> Lasers,
    IReadOnlyList<MiningModifier> Modules,
    IReadOnlyList<MiningModifier> Gadgets,
    IReadOnlyList<MiningShipPort> ShipPorts)
{
    public static MiningCatalog Empty { get; } = new([], [], [], [], []);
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
