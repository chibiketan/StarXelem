namespace StarXelem.Services.Planet.Map;

/// <summary>Zone de la légende du calque « Terrain ».</summary>
/// <param name="Index">Valeur de la zone dans la carte du jeu.</param>
/// <param name="Name">Nom affiché, donné par StarXelem : le jeu n'a que des noms de fichiers.</param>
/// <param name="Color">Couleur <c>0xRRGGBB</c>.</param>
/// <param name="Family">Famille de la légende, vide s'il n'y en a pas.</param>
public sealed record PlanetTerrainZone(int Index, string Name, uint Color, string Family = "");

/// <summary>Étiquette de biome de la légende.</summary>
/// <param name="Key">Clé de l'option <c>--map-terrain</c>.</param>
/// <param name="Opacity">Opacité sur la carte : faible pour l'eau stagnante et les zones sèches, très étendues, qui cacheraient le reste.</param>
public sealed record PlanetTerrainTagInfo(PlanetTerrainTags Tag, string Key, string Name, uint Color, double Opacity);

/// <summary>Noms et couleurs des zones et des étiquettes du calque « Terrain ».</summary>
public sealed class PlanetTerrainLegend
{
    private const string Plains = "Plaines";
    private const string Hills = "Collines et canyons";
    private const string Mountains = "Montagnes";

    /// <summary>Famille et couleur d'une zone ajoutée par une mise à jour du jeu : elle garde son nom de fichier.</summary>
    private const string Others = "Autres";
    private const uint UnknownColor = 0xA4ACBA;

    private static readonly Dictionary<string, (string Name, uint Color, string Family)> EcosystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["flatland_tundra_01"] = ("Toundra", 0x8FBF6A, Plains),
        ["flatland_rivers_02"] = ("Plaine à rivières", 0x4FB79A, Plains),
        ["flatland_hills_03"] = ("Plaine vallonnée", 0xB5CC5C, Plains),
        ["flatland_marsh_02"] = ("Marais", 0x3E8F6B, Plains),
        ["terrain_02_flatland_01"] = ("Plaine", 0xD3DB8E, Plains),
        ["hill_wasteland_03"] = ("Collines désolées", 0xD9A25B, Hills),
        ["canyon_coast_02"] = ("Canyons côtiers", 0xF0C98A, Hills),
        ["hills_swirly_eroded_02"] = ("Collines érodées", 0xC77B3E, Hills),
        ["terrain_01_hills_01"] = ("Collines type 1", 0xE8894F, Hills),
        ["terrain_01_hills_02"] = ("Collines type 2", 0xB9633F, Hills),
        ["mountain_scree_05"] = ("Montagnes d'éboulis", 0x9C8CF0, Mountains),
        ["mountain_swirly_eroded_03"] = ("Montagnes érodées", 0x6F6AD6, Mountains),
        ["terrain_01_mountain_01"] = ("Montagnes type 1", 0xC3A4F5, Mountains),
        ["terrain_01_mountain_02"] = ("Montagnes type 2", 0xA06AD0, Mountains),
        ["terrain_01_mountain_03"] = ("Montagnes type 3", 0x7E8CE8, Mountains),
        ["terrain_01_mountain_04"] = ("Montagnes type 4", 0xD58BE0, Mountains),
    };

    private static readonly Dictionary<string, (string Name, uint Color, string Family)> GeologyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["limestone_01"] = ("Calcaire 1", 0x5FC3D9, ""),
        ["limestone_02"] = ("Calcaire 2", 0x3C7FC0, ""),
        ["granite_01"] = ("Granite 1", 0xE58A6B, ""),
        ["granite_02"] = ("Granite 2", 0xB04F78, ""),
    };

    /// <summary>Sols de Nyx I, dans l'ordre de la carte des sols (<see cref="PlanetBiomeTags.SaturatedSoil"/> en dernier).</summary>
    private static readonly PlanetTerrainZone[] SoilZones =
    [
        new(0, "Plage", 0xE8DDB0), new(1, "Aride", 0xE3B15A), new(2, "Semi-aride", 0xB9C26A), new(3, "Équilibré", 0x5FAE6E), new(4, "Saturé", 0x4A7FD0),
    ];

    private PlanetTerrainLegend(IReadOnlyList<PlanetTerrainZone> ecosystems, IReadOnlyList<PlanetTerrainZone> geologies, IReadOnlyList<PlanetTerrainZone> soils)
    {
        Ecosystems = ecosystems;
        Geologies = geologies;
        Soils = soils;
    }

    /// <summary>Étiquettes, dans l'ordre de la légende.</summary>
    public static IReadOnlyList<PlanetTerrainTagInfo> Tags { get; } =
    [
        new(PlanetTerrainTags.LooseRock, "rock", "Roches éparses", 0xFFD166, .68),
        new(PlanetTerrainTags.RockField, "field", "Champ de rochers", 0xFF6B4A, .68),
        new(PlanetTerrainTags.StagnantWater, "stagnant", "Eau stagnante", 0x39E6D0, .38),
        new(PlanetTerrainTags.TooDryForGrass, "dry", "Trop sec pour l'herbe", 0xF7A8D8, .38),
    ];

    /// <summary>Écosystèmes rangés par famille.</summary>
    public IReadOnlyList<PlanetTerrainZone> Ecosystems { get; }

    public IReadOnlyList<PlanetTerrainZone> Geologies { get; }

    public IReadOnlyList<PlanetTerrainZone> Soils { get; }

    public static PlanetTerrainLegend From(PlanetMapData data)
    {
        var ale = data.Terrain.Data.Ale;
        var soils = data.Terrain.Data.Soil.Distinct().ToHashSet();
        return Create(data.Terrain.Data.EcoNames, ale.GeologySetGuids.Select(g => data.Catalog.Geologies[g].Name).ToList(), soils);
    }

    /// <param name="ecosystems">Noms des écosystèmes, dans l'ordre de leur index.</param>
    /// <param name="geologies">Noms des géologies, dans l'ordre de leur index.</param>
    /// <param name="soils">Sols présents sur la planète.</param>
    public static PlanetTerrainLegend Create(IReadOnlyList<string> ecosystems, IReadOnlyList<string> geologies, IReadOnlySet<byte> soils)
    {
        string[] order = [Plains, Hills, Mountains, Others];
        return new PlanetTerrainLegend(
            ecosystems.Select((n, i) => Zone(EcosystemNames, n, i, Others)).OrderBy(z => Array.IndexOf(order, z.Family)).ThenBy(z => z.Index).ToList(),
            geologies.Select((n, i) => Zone(GeologyNames, n, i, "")).ToList(),
            soils.Order().Select(s => s < SoilZones.Length ? SoilZones[s] : new PlanetTerrainZone(s, $"Sol {s}", UnknownColor)).ToList());
    }

    public IReadOnlyList<PlanetTerrainZone> Zones(PlanetTerrainZoneKind kind) => kind switch
    {
        PlanetTerrainZoneKind.Ecosystem => Ecosystems,
        PlanetTerrainZoneKind.Geology => Geologies,
        PlanetTerrainZoneKind.Soil => Soils,
        _ => [],
    };

    private static PlanetTerrainZone Zone(Dictionary<string, (string Name, uint Color, string Family)> names, string file, int index, string otherFamily)
    {
        // les écosystèmes sont nommés « flatland_tundra_01/flatland_tundra_01_data » : le dossier suffit
        var name = file.Split('/')[0];
        return names.TryGetValue(name, out var known)
            ? new PlanetTerrainZone(index, known.Name, known.Color, known.Family)
            : new PlanetTerrainZone(index, name, UnknownColor, otherFamily);
    }
}
