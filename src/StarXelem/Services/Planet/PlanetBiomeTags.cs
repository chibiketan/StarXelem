namespace StarXelem.Services.Planet;

/// <summary>Étiquettes de biome du jeu (<c>WorldBuilder::EBiomeTags</c>), dans l'ordre des bits (table de noms de l'exe en <c>0x1484abc20</c>).</summary>
[Flags]
public enum PlanetBiomeTag : uint
{
    None = 0,
    Flowers = 1u << 0,
    LowGrass = 1u << 1,
    HighGrass = 1u << 2,
    Undergrowth = 1u << 3,
    Bush = 1u << 4,
    Toxic = 1u << 5,
    Fungus = 1u << 6,
    FaunaSustaining = 1u << 7,
    ConiferousTree = 1u << 8,
    DeciduousTree = 1u << 9,
    DenseCanopy = 1u << 10,
    TallTree = 1u << 11,
    Freshwater = 1u << 12,
    Saltwater = 1u << 13,
    StagnantWater = 1u << 14,
    Beach = 1u << 15,
    Acid = 1u << 16,
    Trash = 1u << 17,
    RockField = 1u << 18,
    LooseRock = 1u << 19,
    SolidRock = 1u << 20,
}

/// <summary>Valeurs des étiquettes de roche en un point (avant comparaison aux seuils).</summary>
/// <param name="Rock">1 − Π(1 − w) sur les rochers de la géologie (tous ont un affleurement minimal ≥ 0,2 et contenant 0,5 sur Nyx I).</param>
/// <param name="Aggregate">Affleurement au point, couche intermédiaire comprise.</param>
/// <param name="SoilDepth">Profondeur de sol au point, en mètres.</param>
/// <param name="Slope">Pente au point (1 − cos).</param>
/// <param name="Geology">Géologie au point (0 à 3).</param>
public readonly record struct PlanetRockTagValues(double Rock, double Aggregate, double SoilDepth, double Slope, int Geology);

/// <summary>
/// Étiquettes de biome de <c>PlanetV5::ScatterGeneratorCPU::GetBiome</c> (<c>0x142a52cb0</c>), une par tuile de 122 m, lues à son coin
/// (petits u et v) : <c>Generate</c> (<c>0x142b08a40</c>) retranche une demi-tuile (<c>+0x1604</c>) au centre de la tuile.
/// Loose Rock : 1 − Π(1 − w) ≥ 0,1 sur les rochers dont l'affleurement minimal est ≥ 0,2 ; Rock Field : ≥ 0,4 sur ceux dont la plage
/// d'affleurement contient 0,5. Le poids w d'un rocher (<c>0x1429b1520</c>) : probabilité de sa classe de taille × pente dans la plage
/// × √lissage du sol × influence de l'affleurement, arrondi en demi-précision.
/// </summary>
/// <remarks>Les couvre-sols suivent une autre formule, qui lit deux champs du point non identifiés : ils sont ignorés ici.</remarks>
public sealed class PlanetBiomeTags
{
    public const double LooseRockThreshold = .1;

    /// <summary>Seuil lu dans l'exe, pas encore vérifié en jeu. Sur Nyx I, les mêmes rochers comptent pour les deux étiquettes.</summary>
    public const double RockFieldThreshold = .4;

    // Eau stagnante : au coin de la tuile, poids du sol saturé > 0,5 et altitude < 15 m ; au centre de la cellule, altitude > −8 m.
    public const double StagnantWaterMinWeight = .5;
    public const double StagnantWaterMaxTileAltitude = 15;
    public const double StagnantWaterMinCellAltitude = -8;

    /// <summary>Numéro du sol saturé (<c>saturated_01</c>) dans la carte des sols.</summary>
    public const byte SaturatedSoil = 4;

    private readonly PlanetTerrain _terrain;
    private readonly (double[] Probs, (PlanetGeoAsset Asset, int SizeClass, double SlopeMax)[] Rocks)[] _geo;

    public PlanetBiomeTags(PlanetTerrain terrain, PlanetGeoCatalog catalog)
    {
        _terrain = terrain;
        var ale = terrain.Data.Ale;
        _geo = new (double[], (PlanetGeoAsset, int, double)[])[ale.GeologySetGuids.Count];
        for (var g = 0; g < _geo.Length; g++)
        {
            var set = catalog.Geologies[ale.GeologySetGuids[g]];
            var probs = set.SizeProbabilities.Take(16).ToArray();
            var rocks = set.ScatteredAssets.Select(a => catalog.Assets.GetValueOrDefault(a)).OfType<PlanetGeoAsset>()
                .Where(a => !a.GroundCover)
                .Select(a => (a, PlanetMath.SizeClass(probs.Length, a.AggregateSize), PlanetMath.SlopeFromDegrees(a.SlopeMaxDeg)))
                .ToArray();
            _geo[g] = (probs, rocks);
        }
    }

    /// <summary>Valeurs au coin de la tuile qui contient la cellule <c>(cx, cy)</c> de la face (point lu par le jeu).</summary>
    public PlanetRockTagValues AtCellTile(int face, int cx, int cy)
    {
        var (u, v) = _terrain.Grid.TileCorner(cx, cy);
        return At(face, u, v);
    }

    /// <summary>
    /// Étiquette Loose Rock de la cellule <c>(cx, cy)</c> (cellules de 2R / 2¹⁸) : valeur ≥ 0,1 au coin de sa tuile de 122 m.
    /// Conforme aux relevés en jeu : béryl, glacosite et feynmaline vus, deux cellules vides (2026-12-20 au 2026-12-23).
    /// </summary>
    public bool IsLooseRockAtCell(int face, int cx, int cy)
    {
        var (u, v) = _terrain.Grid.TileCorner(cx, cy);
        var tiles = new MediumTileCache();
        var (agg, soil, geo) = Layers(face, u, v, tiles);
        // l'inclinaison du sol coûte cher à mesurer, et ne peut que baisser la valeur
        return RockValue(geo, agg, soil, 0) >= LooseRockThreshold
               && RockValue(geo, agg, soil, _terrain.GroundPoint(face, u, v, tiles).Slope) >= LooseRockThreshold;
    }

    /// <summary>
    /// Étiquette eau stagnante de la cellule <c>(cx, cy)</c>, au coin de sa tuile de 122 m. Conforme aux relevés en jeu : un pouchweed vu,
    /// et deux amas de sadaryx prévus par la lecture au centre, trouvés vides (2026-12-19 et 2026-12-20).
    /// </summary>
    public bool IsStagnantWaterAtCell(int face, int cx, int cy)
    {
        var (tileU, tileV) = _terrain.Grid.TileCorner(cx, cy);
        if (SaturatedSoilWeight(_terrain.CubeToSphere(face, tileU, tileV)) <= StagnantWaterMinWeight
            || _terrain.AltitudeWithRelief(face, tileU, tileV) >= StagnantWaterMaxTileAltitude)
        {
            return false;
        }
        var (u, v) = _terrain.Grid.CellCenter(cx, cy);
        return _terrain.AltitudeWithRelief(face, u, v) > StagnantWaterMinCellAltitude;
    }

    /// <summary>
    /// Étiquettes Loose Rock, Rock Field et eau stagnante de la tuile de 122 m <c>(tx, ty)</c>, pour la carte. Mêmes règles que les méthodes par cellule,
    /// sauf l'altitude minimale de l'eau stagnante, que le jeu mesure dans chaque cellule.
    /// </summary>
    public PlanetBiomeTag MapTagsAtTile(int face, int tx, int ty)
    {
        var tags = PlanetBiomeTag.None;
        var u = tx * _terrain.Grid.TileSize;
        var v = ty * _terrain.Grid.TileSize;
        var tiles = new MediumTileCache();
        var (agg, soil, geo) = Layers(face, u, v, tiles);
        if (RockValue(geo, agg, soil, 0) >= LooseRockThreshold)
        {
            var value = RockValue(geo, agg, soil, _terrain.GroundPoint(face, u, v, tiles).Slope);
            tags |= value >= LooseRockThreshold ? PlanetBiomeTag.LooseRock : 0;
            tags |= value >= RockFieldThreshold ? PlanetBiomeTag.RockField : 0;
        }
        if (SaturatedSoilWeight(_terrain.CubeToSphere(face, u, v)) > StagnantWaterMinWeight && _terrain.AltitudeWithRelief(face, u, v) < StagnantWaterMaxTileAltitude)
        {
            tags |= PlanetBiomeTag.StagnantWater;
        }
        return tags;
    }

    /// <summary>
    /// Herbe possible dans la cellule <c>(cx, cy)</c> : assez de pluie au coin de sa tuile de 122 m. Ce n'est qu'une estimation des étiquettes Low Grass
    /// et High Grass : la dispersion des plantes n'est pas simulée. Conforme aux relevés de dolivine : 13 et 36 cristaux vus en zone humide
    /// (2026-12-20 et 2026-12-24), un amas prévu trouvé vide en zone sèche (2026-12-24).
    /// </summary>
    public bool IsGrassPossibleAtCell(int face, int cx, int cy)
    {
        var (u, v) = PlanetTerrain.GameUv(_terrain.TileCorner(face, cx, cy));
        var x = (int)(u * PlanetTerrainData.GlobalWidth) & (PlanetTerrainData.GlobalWidth - 1);
        var y = Math.Clamp((int)(v * PlanetTerrainData.GlobalHeight), 0, PlanetTerrainData.GlobalHeight - 1);
        return _terrain.Data.GrassRainfall[y * PlanetTerrainData.GlobalWidth + x];
    }

    /// <summary>
    /// Poids du sol saturé en un point (<c>0x1429b3c40</c>) : B-spline quadratique 3 × 3 sur la carte des sols (2048 × 1024),
    /// centrée sur le pixel le plus proche.
    /// </summary>
    public double SaturatedSoilWeight(UnitVector p)
    {
        var c = _terrain.PointContext(p);
        var x = c.U * PlanetTerrainData.ZoneWidth;
        var y = c.V * PlanetTerrainData.ZoneHeight;
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = x - ix;
        var fy = y - iy;
        if (fx >= .5)
        {
            fx -= 1;
            ix += 1;
        }
        if (fy >= .5)
        {
            fy -= 1;
            iy += 1;
        }
        Span<double> wx = [.5 * (.5 - fx) * (.5 - fx), .75 - fx * fx, .5 * (fx + .5) * (fx + .5)];
        Span<double> wy = [.5 * (.5 - fy) * (.5 - fy), .75 - fy * fy, .5 * (fy + .5) * (fy + .5)];
        var soil = _terrain.Data.Soil;
        var sum = 0.0;
        for (var b = 0; b < 3; b++)
        {
            var row = Math.Clamp(iy + b - 1, 0, PlanetTerrainData.ZoneHeight - 1) * PlanetTerrainData.ZoneWidth;
            for (var a = 0; a < 3; a++)
            {
                if (soil[row + ((ix + a - 1) & (PlanetTerrainData.ZoneWidth - 1))] == SaturatedSoil)
                {
                    sum += wy[b] * wx[a];
                }
            }
        }
        return sum;
    }

    /// <summary>Valeurs au point <c>(u, v)</c> de la face.</summary>
    public PlanetRockTagValues At(int face, double u, double v)
    {
        var tiles = new MediumTileCache();
        var (agg, soil, geo) = Layers(face, u, v, tiles);
        var slope = _terrain.GroundPoint(face, u, v, tiles).Slope;
        return new PlanetRockTagValues(RockValue(geo, agg, soil, slope), agg, soil, slope, geo);
    }

    /// <summary>Affleurement et épaisseur du sol, couche intermédiaire comprise, et géologie au point <c>(u, v)</c> de la face.</summary>
    private (double Aggregate, double Soil, int Geology) Layers(int face, double u, double v, MediumTileCache tiles)
    {
        var p = _terrain.CubeToSphere(face, u, v);
        var c = _terrain.PointContext(p);
        var layer = _terrain.MediumLayer(face, u, v, p, _terrain.Grid.MediumTileSize, tiles);
        return (PlanetTerrain.AddLayerToAggregate(_terrain.Aggregate(c), layer), PlanetTerrain.AddLayerToSoil(_terrain.SoilDepth(c), layer),
            _terrain.Data.Geology[PlanetTerrain.ZoneIndex(p)]);
    }

    private double RockValue(int geo, double agg, double soil, double slope)
    {
        var (probs, rocks) = _geo[geo];
        var keep = 1.0;
        foreach (var (a, k, slopeMax) in rocks)
        {
            var w = (double)(Half)Weight(a, probs[k], slopeMax, agg, soil, slope);
            if (w >= .001)
            {
                keep *= 1 - w;
            }
        }
        return 1 - keep;
    }

    private static double Weight(PlanetGeoAsset a, double sizeProb, double slopeMax, double agg, double soil, double slope)
    {
        if (slope > slopeMax)
        {
            return 0;
        }
        var m = a.MaxSoilDepth;
        var s = Math.Sqrt(PlanetMath.Smooth((soil - m) / (m / 2 - m)));
        if (s <= 1e-6)
        {
            return 0;
        }
        var mid = (a.AggregateSize + a.AggregateSizeMax) / 2;
        var v = PlanetMath.Smooth((agg - a.AggregateSize) / (mid - a.AggregateSize)) * PlanetMath.Smooth((agg - a.AggregateSizeMax) / (mid - a.AggregateSizeMax));
        var infl = v > 0 ? Math.Sqrt(v) : 0;
        return sizeProb * s * infl;
    }
}
