using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Calque « Terrain » de la carte (maquette du 2027-01-01) : zones (écosystème, géologie, sol) et étiquettes de biome, calculées à la demande pour la
/// vue. Le calcul des minerais et <c>planets.db</c> n'en dépendent pas.
/// </summary>
public sealed class PlanetTerrainOverlay : IDisposable
{
    /// <summary>Zones : 15 m par pixel, assez fin pour des cartes du jeu de 1,5 et 3 km.</summary>
    private const int ZoneMaxLevel = 9;

    /// <summary>Étiquettes : à ce niveau, un pixel est exactement une tuile de 122 m du jeu.</summary>
    internal const int TagMaxLevel = 6;

    /// <summary>Opacité des zones, et gain qui rend leur couleur sur un sol plat aussi claire que dans la légende (gris moyen du fond : 78).</summary>
    private const double ZoneOpacity = .55;
    private const double ZoneGain = ZoneOpacity * .85 * 255 / 78;

    private readonly PlanetMapData _data;
    private readonly PlanetBiomeTags _biome;
    private (PlanetTerrainZoneKind Kind, ulong Hidden) _zoneColorsOf;
    private PlanetTerrainTags _tagColorsOf;
    private int[] _zoneColors = [];
    private int[] _tagColors = [];

    /// <param name="ready">Une tuile est prête ; appelé hors du fil de l'interface.</param>
    public PlanetTerrainOverlay(PlanetMapData data, PlanetTerrainLegend legend, Action ready, ILogger? logger = null)
    {
        _data = data;
        _biome = new PlanetBiomeTags(data.Terrain, data.Catalog);
        Legend = legend;
        ZoneTiles = new PlanetTerrainTileSet(ZoneMaxLevel, ReadZones, ready, logger);
        TagTiles = new PlanetTerrainTileSet(TagMaxLevel, ReadTags, ready, logger);
    }

    public PlanetTerrainLegend Legend { get; }

    internal PlanetTerrainTileSet ZoneTiles { get; }

    internal PlanetTerrainTileSet TagTiles { get; }

    /// <summary>Nom des zones du point, et de ses étiquettes si demandé : « Marais · Calcaire 1 · sol saturé · eau stagnante ».</summary>
    public string Describe(UnitVector p, bool withTags)
    {
        var parts = new List<string>();
        var zone = new ZoneValue(ZoneAt(p));
        if (zone.IsWater)
        {
            parts.Add("Eau");
        }
        else
        {
            parts.Add(Name(Legend.Ecosystems, zone.Ecosystem));
            parts.Add(Name(Legend.Geologies, zone.Geology));
            parts.Add($"sol {Name(Legend.Soils, zone.Soil).ToLowerInvariant()}");
        }
        if (withTags)
        {
            var (face, u, v) = p.ToCube(_data.Terrain.Radius);
            var size = _data.Terrain.Grid.TileSize;
            var tags = TagsAt(face, (int)Math.Floor(u / size), (int)Math.Floor(v / size));
            parts.AddRange(PlanetTerrainLegend.Tags.Where(t => tags.HasFlag(t.Tag)).Select(t => t.Name.ToLowerInvariant()));
        }
        return string.Join(" · ", parts);
    }

    public void Dispose()
    {
        ZoneTiles.Dispose();
        TagTiles.Dispose();
    }

    /// <summary>
    /// Couleurs des zones, à poser avec le mode de fusion Overlay. Sur un fond de composante inférieure à 0,5, ce qui est toujours le cas de la carte, ce
    /// mode donne 2 × source × fond : la source vaut donc la moitié du facteur voulu, et l'ombrage du relief est gardé.
    /// </summary>
    internal int[] ZoneColors(PlanetTerrainStyle style)
    {
        if (_zoneColors.Length > 0 && _zoneColorsOf == (style.Zone, style.HiddenZones))
        {
            return _zoneColors;
        }
        var byIndex = Legend.Zones(style.Zone).Where(z => (style.HiddenZones >> z.Index & 1) == 0).ToDictionary(z => z.Index, z => ZoneSource(z.Color));
        var colors = new int[ushort.MaxValue + 1];
        for (var i = 0; i < colors.Length; i++)
        {
            var zone = new ZoneValue((ushort)i);
            var index = style.Zone switch
            {
                PlanetTerrainZoneKind.Ecosystem => zone.Ecosystem,
                PlanetTerrainZoneKind.Geology => zone.Geology,
                _ => zone.Soil,
            };
            colors[i] = zone.IsWater ? 0 : byIndex.GetValueOrDefault(index);
        }
        _zoneColorsOf = (style.Zone, style.HiddenZones);
        return _zoneColors = colors;
    }

    /// <summary>Couleurs des étiquettes affichées, les plus étendues (donc les plus transparentes) sous les autres.</summary>
    internal int[] TagColors(PlanetTerrainTags shown)
    {
        if (_tagColors.Length > 0 && _tagColorsOf == shown)
        {
            return _tagColors;
        }
        var colors = new int[16];
        for (var i = 0; i < colors.Length; i++)
        {
            double a = 0, r = 0, g = 0, b = 0;
            foreach (var tag in PlanetTerrainLegend.Tags.Where(t => ((PlanetTerrainTags)i & shown).HasFlag(t.Tag)).OrderBy(t => t.Opacity))
            {
                var keep = 1 - tag.Opacity;
                a = a * keep + 255 * tag.Opacity;
                r = r * keep + (tag.Color >> 16 & 255) * tag.Opacity;
                g = g * keep + (tag.Color >> 8 & 255) * tag.Opacity;
                b = b * keep + (tag.Color & 255) * tag.Opacity;
            }
            colors[i] = Pack(a, r, g, b);
        }
        _tagColorsOf = shown;
        return _tagColors = colors;
    }

    private static int ZoneSource(uint color)
    {
        static double Half(uint c) => 255 * (1 - ZoneOpacity + c / 255.0 * ZoneGain) / 2;
        return Pack(255, Half(color >> 16 & 255), Half(color >> 8 & 255), Half(color & 255));
    }

    private static int Pack(double a, double r, double g, double b)
    {
        static uint C(double v) => (uint)Math.Clamp((int)Math.Round(v), 0, 255);
        return unchecked((int)(C(a) << 24 | C(r) << 16 | C(g) << 8 | C(b)));
    }

    private static string Name(IReadOnlyList<PlanetTerrainZone> zones, int index) => zones.FirstOrDefault(z => z.Index == index)?.Name ?? $"n° {index}";

    private void ReadZones(PlanetTileKey key, int y, Span<ushort> row)
    {
        var terrain = _data.Terrain;
        var size = 2 * terrain.Radius / (1 << Math.Max(0, key.Level));
        for (var x = 0; x < row.Length; x++)
        {
            var p = key == PlanetTerrainTileSet.Global
                ? PlanetMapView.ToVector(90 - (y + .5) * 180.0 / PlanetMapTiles.GlobalHeight, (x + .5) * 360.0 / PlanetMapTiles.GlobalWidth)
                : terrain.CubeToSphere(key.Face, -terrain.Radius + (key.I + (x + .5) / PlanetMapTiles.TilePixels) * size,
                    -terrain.Radius + (key.J + (y + .5) / PlanetMapTiles.TilePixels) * size);
            row[x] = ZoneAt(p);
        }
    }

    private ushort ZoneAt(UnitVector p)
    {
        var data = _data.Terrain.Data;
        var c = _data.Terrain.Context(p);
        var zone = PlanetTerrain.ZoneIndex(p);
        return ZoneValue.Of(data.Ale.EcoIndex[c.Iv0 * data.Ale.SplatWidth + c.Iu0], data.Geology[zone], data.Soil[zone], _data.IsWater(p));
    }

    private void ReadTags(PlanetTileKey key, int y, Span<ushort> row)
    {
        for (var x = 0; x < row.Length; x++)
        {
            var (tx, ty) = TagTile(key, x, y);
            row[x] = (ushort)TagsAt(key.Face, tx, ty);
        }
    }

    /// <summary>Tuile de 122 m montrée par un pixel : la seule qu'il couvre au niveau <see cref="TagMaxLevel"/>, la première de son carré au-dessus.</summary>
    internal static (int Tx, int Ty) TagTile(PlanetTileKey key, int x, int y)
    {
        var shift = TagMaxLevel - key.Level;
        return (((key.I * PlanetMapTiles.TilePixels + x) << shift) - PlanetGrid.TilesPerSide / 2, ((key.J * PlanetMapTiles.TilePixels + y) << shift) - PlanetGrid.TilesPerSide / 2);
    }

    private PlanetTerrainTags TagsAt(int face, int tx, int ty)
    {
        var tags = PlanetTerrainTags.None;
        var biome = _biome.MapTagsAtTile(face, tx, ty);
        if (biome.HasFlag(PlanetBiomeTag.LooseRock))
        {
            tags |= PlanetTerrainTags.LooseRock;
        }
        if (biome.HasFlag(PlanetBiomeTag.RockField))
        {
            tags |= PlanetTerrainTags.RockField;
        }
        if (biome.HasFlag(PlanetBiomeTag.StagnantWater))
        {
            tags |= PlanetTerrainTags.StagnantWater;
        }
        var cx = tx << PlanetGrid.TileShift;
        var cy = ty << PlanetGrid.TileShift;
        if (!_biome.IsGrassPossibleAtCell(face, cx, cy) && !_data.IsWater(_data.Terrain.TileCorner(face, cx, cy)))
        {
            tags |= PlanetTerrainTags.TooDryForGrass;
        }
        return tags;
    }

    /// <summary>Zones d'un point dans un pixel : eau (bit 0), géologie (bits 1 à 3), sol (bits 4 à 7), écosystème (bits 8 à 15).</summary>
    internal readonly record struct ZoneValue(ushort Value)
    {
        public bool IsWater => (Value & 1) != 0;

        public int Geology => Value >> 1 & 7;

        public int Soil => Value >> 4 & 15;

        public int Ecosystem => Value >> 8;

        public static ushort Of(byte ecosystem, byte geology, byte soil, bool water) =>
            (ushort)(ecosystem << 8 | (soil & 15) << 4 | (geology & 7) << 1 | (water ? 1 : 0));
    }
}
