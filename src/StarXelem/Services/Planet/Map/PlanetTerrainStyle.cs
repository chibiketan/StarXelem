namespace StarXelem.Services.Planet.Map;

/// <summary>Fond de zones du calque « Terrain » : un seul à la fois.</summary>
public enum PlanetTerrainZoneKind
{
    None,
    Ecosystem,
    Geology,
    Soil,
}

/// <summary>Étiquettes de biome du calque « Terrain », cumulables. Les valeurs sont celles des pixels des tuiles d'étiquettes.</summary>
[Flags]
public enum PlanetTerrainTags : ushort
{
    None = 0,
    LooseRock = 1,
    RockField = 2,
    StagnantWater = 4,

    /// <summary>Terre où il ne pleut pas assez pour l'herbe (<see cref="PlanetBiomeTags.IsGrassPossibleAtCell"/>).</summary>
    TooDryForGrass = 8,
}

/// <summary>Choix affichés par le calque « Terrain ».</summary>
/// <param name="Zone">Fond de zones.</param>
/// <param name="HiddenZones">Zones masquées dans la légende : bit n pour la zone d'index n.</param>
/// <param name="Tags">Étiquettes affichées.</param>
public sealed record PlanetTerrainStyle(PlanetTerrainZoneKind Zone, ulong HiddenZones, PlanetTerrainTags Tags)
{
    /// <summary>Largeur de vue, en mètres, au-dessus de laquelle les étiquettes ne sont pas affichées : elles coûtent trop cher à calculer.</summary>
    public const double TagsMaxWidth = 200_000;

    public static PlanetTerrainStyle Empty { get; } = new(PlanetTerrainZoneKind.None, 0, PlanetTerrainTags.None);

    public bool IsEmpty => Zone == PlanetTerrainZoneKind.None && Tags == PlanetTerrainTags.None;
}
