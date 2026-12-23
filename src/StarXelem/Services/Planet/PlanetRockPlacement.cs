using System.Collections.Concurrent;

namespace StarXelem.Services.Planet;

/// <summary>Modèle de rocher d'une géologie, dans l'ordre du fichier <c>.geology</c>.</summary>
/// <param name="Index">Numéro global (géologies de <c>nyx1.ale</c> mises bout à bout) : il entre dans le hachage du choix du modèle.</param>
/// <param name="Rank">Rang dans <c>scatteredAssets</c>.</param>
public sealed record PlanetRockModel(int Index, int Geology, int Rank, PlanetGeoAsset Asset);

/// <summary>Rocher minable placé dans une cellule gagnante.</summary>
/// <param name="U">Position sur la face du cube, en mètres.</param>
/// <param name="Altitude">Altitude du sol au point, en mètres.</param>
/// <param name="Model">Numéro global du modèle (<see cref="PlanetRockModel.Index"/>).</param>
/// <param name="Level">Niveau du point (3 à 6 pour le savrilium).</param>
/// <param name="Aggregate">Affleurement corrigé par la couche intermédiaire.</param>
/// <param name="Soil">Épaisseur de sol corrigée, en mètres.</param>
/// <param name="Weight">Poids du modèle choisi (demi-précision).</param>
/// <param name="DrawRatio">Tirage de la cellule divisé par son seuil (0 à 1 : plus il est petit, plus la cellule est sûre).</param>
/// <param name="KeepDraw">Tirage de conservation du rocher (<c>U(s·0x30 + 0x8b7)</c>) : le rocher existe s'il est sous <paramref name="Weight"/>.</param>
/// <param name="BareRock">Classe de la règle de la roche nue (−1 : pas testée ; 0 à 2 : roche ; 3 : sol).</param>
/// <param name="WithoutRule">Présent dans la liste calculée sans la règle de la roche nue.</param>
/// <param name="WithRule">Présent dans la liste calculée avec la règle.</param>
public readonly record struct PlanetRock(
    byte Face, int Cx, int Cy, double U, double V, double Altitude, int Model, byte Level, double Aggregate, double Soil, double SlopeDeg,
    byte Geology, double Weight, double DrawRatio, double KeepDraw, sbyte BareRock, bool WithoutRule, bool WithRule);

/// <summary>Variante du calcul, pour la confiance (<c>sensib.py</c>) : décalage de l'affleurement et du sol, pas de la pente, tuile et poids de la couche intermédiaire.</summary>
/// <param name="SlopeStep">Demi-pas des différences centrées de la pente, en mètres (2 par défaut).</param>
/// <param name="MediumTileSize">Taille de tuile de la couche intermédiaire, en mètres (rayon / 2¹⁴ par défaut).</param>
/// <param name="MediumScale">Poids de la couche intermédiaire (0 : sans couche).</param>
public sealed record PlanetRockVariant(string Name, double AggregateOffset = 0, double SoilOffset = 0, double SlopeStep = 2, double? MediumTileSize = null,
    double MediumScale = 1)
{
    public static readonly PlanetRockVariant Reference = new("référence");

    /// <summary>Les 9 variantes de <c>sensib.py</c>, dans son ordre ; les 7 premières (affleurement, sol, pente) comptent pour la confiance moyenne.</summary>
    public static readonly IReadOnlyList<PlanetRockVariant> Sensitivity =
    [
        new("affleurement +0,04", AggregateOffset: .04), new("affleurement −0,04", AggregateOffset: -.04),
        new("affleurement +0,08", AggregateOffset: .08), new("affleurement −0,08", AggregateOffset: -.08),
        new("sol +0,2 m", SoilOffset: .2), new("sol −0,2 m", SoilOffset: -.2), new("pente 4 m", SlopeStep: 4),
        new("tuile 32 m", MediumTileSize: 32), new("sans couche", MediumScale: 0),
    ];
}

/// <summary>Confiance d'un amas (<c>zonesav.py</c>, <c>livrer.py</c>).</summary>
public enum PlanetRockConfidence
{
    /// <summary>Présent dans moins de 5 des 7 variantes d'affleurement, de sol et de pente.</summary>
    Weak,

    /// <summary>Présent dans au moins 5 des 7 variantes d'affleurement, de sol et de pente.</summary>
    Medium,

    /// <summary>Présent dans les 9 variantes, et tirage de la cellule à plus de 1,7 % sous son seuil.</summary>
    Strong,
}

/// <summary>Amas : les rochers d'une même cellule.</summary>
/// <param name="X">Position dans le repère de la planète, en mètres : moyenne des directions des rochers × (rayon + altitude moyenne).</param>
/// <param name="BiggestModelSize">Taille du plus gros modèle, en mètres.</param>
/// <param name="SlopeDeg">Pente la plus forte des rochers, en degrés.</param>
public sealed record PlanetRockCluster(
    byte Face, int Cx, int Cy, double X, double Y, double Z, double Altitude, int Rocks, double BiggestModelSize, double SlopeDeg, double DrawRatio,
    double MinWeight, double Latitude, double Longitude);

/// <summary>
/// Points candidats, choix du modèle et règle de la roche nue dans les cellules gagnantes d'une distribution
/// (portage de <c>savrilium.py</c> et <c>roche.py</c> ; lecture de l'exe LIVE 5.0.205.33738 :
/// <c>FUN_142b11ce0</c>, <c>FUN_1429b1c20</c>, <c>0x142a4fc20</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Points.</b> Tuile de niveau 14 (122,07 m, 16 × 16 cellules) de hachage <c>T = M(ix·0x1f123bb5 + iy·0x05491333)</c>. Au niveau L, un point
/// par carré de 122,07 / 2^L m, numéroté <c>(4^L − 1)/3 + rang de Morton</c>. Un modèle de taille S ne peut naître que sur un point de taille
/// p = 2 × 122,07 / 2^L comprise entre S/2 et 2S : les niveaux se déduisent donc des tailles des modèles de la distribution.
/// </para>
/// <para>
/// <b>Choix du modèle.</b> Candidats : les modèles de la géologie de la cellule, dans l'ordre du fichier. Un modèle minable dont la taille est
/// dans la plage de la distribution part d'un poids 1. Les autres modèles de 1 m ou plus sont écartés (<c>w_Scattering_ResourceGridMaxRockSize</c>).
/// Les modèles ordinaires de moins de 1 m ne sont pas gérés (aucun sur Nyx I) : ils sont comptés dans <see cref="UnsupportedModels"/>.
/// </para>
/// <para>
/// <b>Chaîne.</b> Dès qu'un point porte un rocher, les points plus fins de la même cellule sont abandonnés.
/// La règle de la roche nue s'applique avant la chaîne : elle donne une seconde liste (<see cref="PlanetRock.WithRule"/>).
/// </para>
/// <para>
/// <b>Préfiltres hérités du script</b> (pour retrouver la même liste) : affleurement au centre de la cellule ≥ affleurement minimal − 0,34, au point
/// ≥ affleurement minimal − 0,252.
/// </para>
/// </remarks>
public sealed class PlanetRockPlacement
{
    /// <summary>Taille maximale des modèles ordinaires gardés dans une cellule gagnante (<c>DAT_14a311534</c>, 1 m).</summary>
    public const double ResourceGridMaxRockSize = 1.0;

    /// <summary>Taille de point sous laquelle un rocher reste permis sur sol (classe 3) par la règle de la roche nue.</summary>
    public const double BareRockMaxPointSize = 6.0;

    private const uint Golden = 0x9e3779b9;
    private const uint DrawXor = 0x632be5ab;

    private readonly PlanetTerrain _terrain;
    private readonly PlanetTerrainData _data;
    private readonly double _tile;
    private readonly double _cell;
    private readonly double _mediumTile;

    public PlanetRockPlacement(PlanetTerrain terrain, PlanetGeoCatalog catalog)
    {
        _terrain = terrain;
        _data = terrain.Data;
        _tile = 2 * terrain.Radius / (1 << 14);
        _cell = 2 * terrain.Radius / PlanetCellDraw.CellsPerSide;
        _mediumTile = terrain.TileSize;
        var ale = _data.Ale;
        var models = new List<PlanetRockModel[]>();
        var probs = new List<double[]>();
        var index = 0;
        foreach (var guid in ale.GeologySetGuids)
        {
            var set = catalog.Geologies[guid];
            var list = new List<PlanetRockModel>();
            for (var r = 0; r < set.ScatteredAssets.Count; r++)
            {
                if (catalog.Assets.TryGetValue(set.ScatteredAssets[r], out var a))
                {
                    list.Add(new PlanetRockModel(index + r, models.Count, r, a));
                }
            }
            index += set.ScatteredAssets.Count;
            models.Add([.. list]);
            probs.Add([.. set.SizeProbabilities]);
        }
        Models = models;
        _sizeProbabilities = [.. probs];
        _byIndex = models.SelectMany(m => m).ToDictionary(m => m.Index);
    }

    private readonly double[][] _sizeProbabilities;
    private readonly Dictionary<int, PlanetRockModel> _byIndex;

    /// <summary>Modèles de chaque géologie de la planète.</summary>
    public IReadOnlyList<PlanetRockModel[]> Models { get; }

    /// <summary>Modèles ordinaires de moins de 1 m rencontrés et ignorés lors du dernier calcul.</summary>
    public long UnsupportedModels { get; private set; }

    /// <summary>Nombre de cœurs utilisés par le calcul (−1 : tous). L'application en laisse un libre pour l'interface.</summary>
    public int MaxParallelism { get; init; } = -1;

    public PlanetRockModel Model(int index) => _byIndex[index];

    /// <summary>Le modèle porte la distribution : minable, et sa taille est dans la plage de la distribution (<c>FUN_142adf3b0</c>).</summary>
    public static bool Carries(PlanetGeoAsset a, PlanetDistribution d) =>
        a.PromotionType == "eMineable" && d.AssetSizeMin <= a.Size && a.Size <= d.AssetSizeMax;

    /// <summary>Taille d'un point du niveau <paramref name="level"/> : deux fois le côté de son carré.</summary>
    public double PointSize(int level) => 2 * _tile / Math.Pow(2, level);

    /// <summary>Niveaux de points où un modèle de la distribution peut naître (taille du point entre S/2 et 2S).</summary>
    public int[] Levels(PlanetDistribution d)
    {
        var sizes = Models.SelectMany(m => m).Where(m => Carries(m.Asset, d)).Select(m => m.Asset.Size).ToArray();
        return Enumerable.Range(0, 15).Where(l => sizes.Any(s => PointSize(l) / 2 <= s && s <= 2 * PointSize(l))).ToArray();
    }

    /// <summary>Rochers de la distribution dans ses cellules gagnantes (avec et sans la règle de la roche nue).</summary>
    /// <param name="variant">Variante du calcul (référence par défaut).</param>
    /// <param name="bareRock">Évaluer la règle de la roche nue (sinon <see cref="PlanetRock.WithRule"/> suit <see cref="PlanetRock.WithoutRule"/>).</param>
    /// <param name="cancellationToken">Arrête le calcul (<see cref="OperationCanceledException"/>).</param>
    public PlanetRock[] Place(PlanetDistributionDraw draw, IEnumerable<PlanetWinningCell> cells, PlanetRockVariant? variant = null, bool bareRock = true,
        CancellationToken cancellationToken = default)
    {
        if (CreateContext(draw, variant ?? PlanetRockVariant.Reference, bareRock) is not { } ctx)
        {
            return [];
        }
        var bag = new ConcurrentBag<List<PlanetRock>>();
        long unsupported = 0;
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = MaxParallelism };
        Parallel.ForEach(cells.Where(c => c.Distribution == draw.Index), options, () => (List: new List<PlanetRock>(), Scratch: new Scratch(), Unsupported: 0L),
            (c, _, acc) =>
            {
                var u = PlaceCell(ctx, c, acc.List, acc.Scratch);
                return (acc.List, acc.Scratch, acc.Unsupported + u);
            },
            acc =>
            {
                bag.Add(acc.List);
                Interlocked.Add(ref unsupported, acc.Unsupported);
            });
        UnsupportedModels = unsupported;
        return [.. bag.SelectMany(l => l).OrderBy(r => r.Face).ThenBy(r => r.Cy).ThenBy(r => r.Cx).ThenBy(r => r.Level).ThenBy(r => r.U)];
    }

    /// <summary>Contexte d'un calcul ; <c>null</c> si aucun modèle ne porte la distribution.</summary>
    private DrawContext? CreateContext(PlanetDistributionDraw draw, PlanetRockVariant variant, bool bareRock)
    {
        var levels = Levels(draw.Distribution);
        if (levels.Length == 0)
        {
            return null;
        }
        var minAggregate = MinAggregate(draw.Distribution);
        return new DrawContext(draw, levels, minAggregate - CellPrefilterMargin, minAggregate - .252 - Math.Max(variant.AggregateOffset, 0), variant,
            variant.MediumTileSize ?? _mediumTile, bareRock);
    }

    /// <summary>
    /// Mémoire de travail d'un fil, réutilisée d'une cellule à l'autre : une cellule de glacosite a jusqu'à 340 points, et en créer les listes à chaque fois
    /// faisait monter le calcul à plus de 16 Go.
    /// </summary>
    private sealed class Scratch
    {
        public readonly List<Point> Points = [];
        public readonly HashSet<(int, int, int)> Carrying = [];
        public readonly List<bool> WithoutRule = [];
        public readonly List<bool> WithRule = [];
    }

    /// <summary>Marge entre l'affleurement au centre de la cellule et celui de ses points.</summary>
    private const double CellPrefilterMargin = .34;

    private double MinAggregate(PlanetDistribution d) => Models.SelectMany(m => m).Where(m => Carries(m.Asset, d)).Min(m => m.Asset.AggregateSize);

    /// <summary>
    /// Filtre des cellules qui peuvent porter un rocher d'une des distributions : le premier test de <see cref="Place"/>, à appliquer dès le départage
    /// pour ne pas garder les autres (toutes celles des autres distributions, et environ un tiers de celles-ci).
    /// </summary>
    public Func<PlanetWinningCell, bool> CellFilter(IEnumerable<PlanetDistributionDraw> draws)
    {
        var limits = new double[256];
        Array.Fill(limits, double.PositiveInfinity);
        foreach (var draw in draws.Where(x => Levels(x.Distribution).Length > 0))
        {
            limits[draw.Index] = MinAggregate(draw.Distribution) - CellPrefilterMargin;
        }
        return c => !double.IsPositiveInfinity(limits[c.Distribution])
                    && !(_terrain.Aggregate(_terrain.Context(_terrain.CubeToSphere(c.Face, (c.Cx + .5) * _cell, (c.Cy + .5) * _cell))) < limits[c.Distribution]);
    }

    private sealed record DrawContext(PlanetDistributionDraw Draw, int[] Levels, double CellPrefilter, double PointPrefilter, PlanetRockVariant Variant,
        double MediumTileSize, bool BareRock);

    private struct Point
    {
        public int Level;
        public int Qx;
        public int Qy;
        public double U;
        public double V;
        public int Model;
        public double Weight;
        public double Altitude;
        public double Aggregate;
        public double Soil;
        public double Slope;
        public double KeepDraw;
        public sbyte BareRock;
        public bool KeptByRule;
    }

    private long PlaceCell(DrawContext ctx, PlanetWinningCell c, List<PlanetRock> output, Scratch scratch)
    {
        var points = scratch.Points;
        int face = c.Face, cx = c.Cx, cy = c.Cy;
        var center = _terrain.CubeToSphere(face, (cx + .5) * _cell, (cy + .5) * _cell);
        if (_terrain.Aggregate(_terrain.Context(center)) < ctx.CellPrefilter)
        {
            return 0;
        }
        var geo = _data.Geology[PlanetTerrain.ZoneIndex(center)];
        var models = Models[geo];
        var probs = _sizeProbabilities[geo];
        var d = ctx.Draw.Distribution;
        var u24 = PlanetCellDraw.Mix(unchecked(PlanetCellDraw.CellHash(cx, cy) + 29u * (uint)ctx.Draw.Index)) >> 8;
        var ratio = u24 * PlanetCellDraw.N24 / PlanetCellDraw.LocalThreshold(ctx.Draw.Threshold, cx, cy, _cell, _terrain.Radius);

        var ix = cx >> 4;
        var iy = cy >> 4;
        var t = PlanetCellDraw.Mix(PlanetCellDraw.CellHash(ix, iy));
        int px = cx & 15, py = cy & 15;
        points.Clear();
        var carries = false;
        long unsupported = 0;
        foreach (var level in ctx.Levels)
        {
            var side = _tile / Math.Pow(2, level);
            var pointSize = 2 * side;
            int f, x0, y0;
            if (level <= 4)
            {
                f = 1;
                x0 = px >> (4 - level);
                y0 = py >> (4 - level);
            }
            else
            {
                f = 1 << (level - 4);
                x0 = px * f;
                y0 = py * f;
            }
            for (var ky = 0; ky < f; ky++)
            {
                for (var kx = 0; kx < f; kx++)
                {
                    int qx = x0 + kx, qy = y0 + ky;
                    var idx = ((1L << (2 * level)) - 1) / 3 + Morton(qx, qy, level);
                    var h = PlanetCellDraw.Mix(unchecked((uint)idx + t * Golden));
                    var jx = PlanetCellDraw.U(h ^ Golden);
                    var jy = PlanetCellDraw.U(unchecked(h + 0xd) ^ Golden);
                    var seed = PlanetCellDraw.Mix(unchecked(h + 0x1d) ^ Golden) >> 8;
                    var pu = ix * _tile + (qx + jx) * side;
                    var pv = iy * _tile + (qy + jy) * side;
                    if (Math.Floor(pu / _cell) != cx || Math.Floor(pv / _cell) != cy)
                    {
                        continue;
                    }
                    var p = new Point { Level = level, Qx = qx, Qy = qy, U = pu, V = pv, Model = -1, BareRock = -1, KeptByRule = true };
                    unsupported += Choose(ref p, face, geo, models, probs, d, seed, pointSize, ctx);
                    if (p.Model >= 0 && ctx.BareRock)
                    {
                        p.BareRock = BareRockType(face, pu, pv);
                        p.KeptByRule = p.BareRock == -1 || (p.BareRock == 3 && pointSize < BareRockMaxPointSize);
                    }
                    carries |= p.Model >= 0;
                    points.Add(p);
                }
            }
        }

        if (!carries)
        {
            return unsupported;
        }

        // chaîne : un point qui porte un rocher abandonne les points plus fins de la même cellule
        var withoutRule = scratch.WithoutRule;
        var withRule = scratch.WithRule;
        Chain(points, ctx.Levels, false, scratch.Carrying, withoutRule);
        Chain(points, ctx.Levels, true, scratch.Carrying, withRule);
        for (var i = 0; i < points.Count; i++)
        {
            if (!withoutRule[i] && !withRule[i])
            {
                continue;
            }
            var p = points[i];
            output.Add(new PlanetRock((byte)face, cx, cy, p.U, p.V, p.Altitude, p.Model, (byte)p.Level, p.Aggregate, p.Soil,
                Math.Acos(1 - p.Slope) * 180 / Math.PI, (byte)geo, p.Weight, ratio, p.KeepDraw, p.BareRock, withoutRule[i], withRule[i]));
        }
        return unsupported;
    }

    private static void Chain(List<Point> points, int[] levels, bool rule, HashSet<(int, int, int)> carrying, List<bool> keep)
    {
        carrying.Clear();
        keep.Clear();
        for (var i = 0; i < points.Count; i++)
        {
            if (points[i].Model >= 0 && (!rule || points[i].KeptByRule))
            {
                carrying.Add((points[i].Level, points[i].Qx, points[i].Qy));
            }
        }
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (p.Model < 0 || (rule && !p.KeptByRule))
            {
                keep.Add(false);
                continue;
            }
            int l = p.Level, x = p.Qx, y = p.Qy;
            var blocked = false;
            while (l > levels[0] && !blocked)
            {
                l--;
                x >>= 1;
                y >>= 1;
                blocked = carrying.Contains((l, x, y));
            }
            keep.Add(!blocked);
        }
    }

    private static long Morton(int x, int y, int level)
    {
        long r = 0;
        for (var b = level - 1; b >= 0; b--)
        {
            r = r * 4 + (((x >> b) & 1) | (((y >> b) & 1) << 1));
        }
        return r;
    }

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Choix du modèle au point (<c>tirage</c> de <c>savrilium.py</c>) ; renvoie le nombre de modèles non gérés rencontrés.</summary>
    private long Choose(ref Point p, int face, int geo, PlanetRockModel[] models, double[] probs, PlanetDistribution d, uint seed, double pointSize,
        DrawContext ctx)
    {
        var variant = ctx.Variant;
        var q = _terrain.CubeToSphere(face, p.U, p.V);
        var c = _terrain.Context(q);
        var ag = _terrain.Aggregate(c);
        if (ag < ctx.PointPrefilter)
        {
            return 0;
        }
        var layer = variant.MediumScale == 0 ? 0 : _terrain.MediumLayer(face, p.U, p.V, q, ctx.MediumTileSize) * variant.MediumScale;
        var a2 = Math.Clamp(ag + .5 * Math.Clamp(layer, 0, 127) / 255 + variant.AggregateOffset, 0, 1);
        var soil = Math.Clamp(_terrain.SoilDepth(c) / 2 + .1 * 257 * layer / 65535, 0, 1) * 2 + variant.SoilOffset;
        var alt = _terrain.GlobalAltitude(c) + _terrain.LocalAltitude(c);
        var slope = _terrain.Slope(face, p.U, p.V, variant.SlopeStep);
        p.Aggregate = a2;
        p.Soil = soil;
        p.Altitude = alt;
        p.Slope = slope;

        var n = probs.Length;
        double total = 0, chosenWeight = 0;
        var chosen = -1;
        long unsupported = 0;
        foreach (var m in models)
        {
            var a = m.Asset;
            if (!Carries(a, d))
            {
                if (a.Size < ResourceGridMaxRockSize && !a.GroundCover)
                {
                    unsupported++;
                }
                continue;
            }
            if (a.Size > 2 * pointSize || a.Size < pointSize * .5)
            {
                continue;
            }
            var slopeOk = slope <= 1 - Math.Cos(a.SlopeMaxDeg * Math.PI / 180) && slope >= 1 - Math.Cos(a.SlopeMinDeg * Math.PI / 180);
            if (!slopeOk)
            {
                continue;
            }
            var lo = a.AggregateSize;
            var hi = a.AggregateSizeMax;
            var sizeClass = Math.Clamp((int)((float)n * (float)lo), 0, n - 1);
            var ms = a.MaxSoilDepth;
            var ws = Math.Sqrt(Smooth((soil - ms) / (ms / 2 - ms)));
            var b = Math.Sqrt(Smooth((a2 - lo) / (1 - lo)) * Smooth((a2 - hi) / (1 - hi)));
            var w = (double)(Half)(probs[sizeClass] * ws * b);
            total += w;
            var x = PlanetCellDraw.U(unchecked(seed * 0x32bu + 0x13u + (uint)m.Index * 0x25u) ^ DrawXor);
            if (w > 0 && x * total < w)
            {
                chosen = m.Index;
                chosenWeight = w;
            }
        }
        p.KeepDraw = PlanetCellDraw.U(unchecked(seed * 0x30u + 0x8b7u) ^ DrawXor);
        var keep = p.KeepDraw < chosenWeight;
        if (keep && alt > 0)
        {
            p.Model = chosen;
            p.Weight = chosenWeight;
        }
        return unsupported;
    }

    // ------------------------------------------------------------------ confiance (sensib.py)

    /// <summary>
    /// Confiance de chaque cellule qui porte au moins un rocher sans la règle : le calcul est refait pour les 9 variantes de
    /// <see cref="PlanetRockVariant.Sensitivity"/> (sans la règle de la roche nue, comme <c>sensib.py</c>).
    /// </summary>
    public Dictionary<(byte Face, int Cx, int Cy), PlanetRockConfidence> Confidence(PlanetDistributionDraw draw, IEnumerable<PlanetWinningCell> cells,
        IEnumerable<PlanetRock> reference, CancellationToken cancellationToken = default)
    {
        // seules les cellules qui portent un rocher dans le calcul de référence sont classées : les variantes n'ont pas à parcourir les autres
        var ratios = new Dictionary<(byte, int, int), double>();
        foreach (var r in reference.Where(r => r.WithoutRule))
        {
            ratios.TryAdd((r.Face, r.Cx, r.Cy), r.DrawRatio);
        }
        var own = cells.Where(c => c.Distribution == draw.Index && ratios.ContainsKey((c.Face, c.Cx, c.Cy))).ToArray();
        var contexts = PlanetRockVariant.Sensitivity.Select(v => CreateContext(draw, v, bareRock: false)).ToArray();
        // par cellule, un bit par variante où elle porte encore un rocher
        var present = new int[own.Length];
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = MaxParallelism };
        Parallel.For(0, own.Length, options, () => (List: new List<PlanetRock>(), Scratch: new Scratch()), (i, _, local) =>
        {
            for (var v = 0; v < contexts.Length; v++)
            {
                if (contexts[v] is not { } ctx)
                {
                    continue;
                }
                local.List.Clear();
                PlaceCell(ctx, own[i], local.List, local.Scratch);
                if (local.List.Exists(r => r.WithoutRule))
                {
                    present[i] |= 1 << v;
                }
            }
            return local;
        }, _ => { });

        var result = new Dictionary<(byte, int, int), PlanetRockConfidence>(own.Length);
        for (var i = 0; i < own.Length; i++)
        {
            var key = (own[i].Face, own[i].Cx, own[i].Cy);
            var seven = System.Numerics.BitOperations.PopCount((uint)present[i] & 0x7f);
            var all = present[i] == (1 << contexts.Length) - 1;
            result[key] = all && ratios[key] < .983 ? PlanetRockConfidence.Strong : seven >= 5 ? PlanetRockConfidence.Medium : PlanetRockConfidence.Weak;
        }
        return result;
    }

    // ------------------------------------------------------------------ règle de la roche nue (roche.py)

    /// <summary>
    /// Classe de la règle de la roche nue au point (<c>0x142a4fc20 → 0x142ae2400 → 0x1429ecd30</c>, <c>roche.type_</c>) :
    /// −1 si le sol domine ou que la règle ne s'applique pas, 0 à 2 pour une face de roche, 3 pour le sol.
    /// </summary>
    public sbyte BareRockType(int face, double u, double v, double e = 2.0)
    {
        var p = _terrain.CubeToSphere(face, u, v);
        var c = _terrain.Context(p);
        var s = Math.Clamp(_terrain.GlobalSoil(c), 0, 1);
        var c9 = _terrain.LocalSoilRaw(c) / 255 - ((1 - s) * .65 + s * .25) + .5;
        var w = Smooth((c9 - .5) / -.175);
        w = Math.Floor(w * 255 + .5) / 255;
        if (c9 > .5 || w <= 0)
        {
            return -1;
        }

        // normale du sol, tournée vers l'extérieur
        (double X, double Y, double Z) G(double a, double b)
        {
            var q = _terrain.CubeToSphere(face, u + a, v + b);
            var r = _terrain.Radius + _terrain.Altitude(q);
            return (q.X * r, q.Y * r, q.Z * r);
        }
        var g1 = G(e, 0);
        var g0 = G(-e, 0);
        var g3 = G(0, e);
        var g2 = G(0, -e);
        double ax = g1.X - g0.X, ay = g1.Y - g0.Y, az = g1.Z - g0.Z;
        double bx = g3.X - g2.X, by = g3.Y - g2.Y, bz = g3.Z - g2.Z;
        double nx0 = ay * bz - az * by, ny0 = az * bx - ax * bz, nz0 = ax * by - ay * bx;
        var nn = Math.Sqrt(nx0 * nx0 + ny0 * ny0 + nz0 * nz0);
        nx0 /= nn;
        ny0 /= nn;
        nz0 /= nn;
        var sg = Math.Sign(nx0 * p.X + ny0 * p.Y + nz0 * p.Z);
        nx0 *= sg;
        ny0 *= sg;
        nz0 *= sg;

        var h = _terrain.GlobalAltitude(c) + _terrain.LocalAltitude(c);
        var sz = p.Z > 0 ? 1.0 : -1.0;
        var sa = p.X / (Math.Abs(p.Z) + 1);
        var sb = p.Y / (Math.Abs(p.Z) + 1);
        var k = 1 / (1 + sa * sa + sb * sb);
        var nx = ((1 + sb * sb - sa * sa) * nx0 - 2 * sa * sb * ny0 - 2 * sa * sz * nz0) * k;
        var ny = ((1 + sa * sa - sb * sb) * ny0 - 2 * sa * sb * nx0 - 2 * sb * sz * nz0) * k;
        var nz = (2 * sb * ny0 + 2 * sa * nx0 + (1 - sa * sa - sb * sb) * sz * nz0) * k * .75;
        var qq = 1 / (Math.Abs(nx) + Math.Abs(ny) + Math.Max(nz, 0));
        double Q(double tt) => Math.Floor(Math.Clamp(tt * qq * .5 + .5, 0, 1) * 255 + .5) / 255 * 2 - 1;
        var X = Q(nx);
        var Y = Q(ny);
        var Z = 1 - Math.Abs(X) - Math.Abs(Y);
        double n2x = X * X, n2y = Y * Y, n2z = Z * Z;
        var n2 = Math.Sqrt(n2x * n2x + n2y * n2y + n2z * n2z);
        n2x /= n2;
        n2y /= n2;
        n2z /= n2;

        const double rep = 31250;
        var sx = sa * .5 + .5;
        var sy = sb * .5 + .5;
        var o = Math.Sin(PlanetTerrain.Frac(sx * rep / 40) * 2 * Math.PI) + Math.Sin(PlanetTerrain.Frac(sy * rep / 40) * 2 * Math.PI) + Math.Sin(h * .5 * .0125);
        var vv = -(rep * .5 * 160 / ((1 + Math.Abs(p.Z)) * 2 * _terrain.Radius)) * (o * 24 + h * .5) * .0125;
        var us = PlanetTerrain.Frac(sx * rep / 2);
        var vs = PlanetTerrain.Frac(sy * rep / 2);
        double R(double tt, double m) => (tt - Math.Clamp(1 - 2 * m, 0, 1) - .35 - (1 - w) * .5) * 10;
        var A = R(Read(_data.RockSide, vs, vv), n2x);
        var B = R(Read(_data.RockSide, us, vv), n2y);
        var C = R(Read(_data.RockTop, us, vs), n2z);
        var soilScore = -Math.Clamp(w - .42, 0, 1) * 5;
        sbyte type = A < B ? (sbyte)1 : (sbyte)0;
        var max = Math.Max(A, B);
        if (max < C)
        {
            type = 2;
        }
        max = Math.Max(max, C);
        if (max < soilScore)
        {
            type = 3;
        }
        return type;
    }

    /// <summary><c>lit</c> : lecture bilinéaire répétée d'une texture de relief 2048 × 2048, poids arrondis au 1/256.</summary>
    private static double Read(float[] tex, double u, double v)
    {
        const int n = 2048;
        const int m = n - 1;
        var x = PlanetTerrain.Frac(u) * n - .5;
        var y = PlanetTerrain.Frac(v) * n - .5;
        var i = (int)Math.Floor(x);
        var j = (int)Math.Floor(y);
        var fx = Math.Round((x - i) * 256) / 256;
        var fy = Math.Round((y - j) * 256) / 256;
        int i0 = i & m, i1 = (i + 1) & m, j0 = j & m, j1 = (j + 1) & m;
        return (tex[j0 * n + i0] * (1 - fx) + tex[j0 * n + i1] * fx) * (1 - fy) + (tex[j1 * n + i0] * (1 - fx) + tex[j1 * n + i1] * fx) * fy;
    }

    // ------------------------------------------------------------------ amas

    /// <summary>
    /// Amas d'une liste de rochers (<c>savr_regle.py</c>) : position = moyenne des directions × (rayon + altitude moyenne), plus gros modèle,
    /// pente la plus forte.
    /// </summary>
    public PlanetRockCluster[] Clusters(IEnumerable<PlanetRock> rocks)
    {
        var result = new List<PlanetRockCluster>();
        foreach (var g in rocks.GroupBy(r => (r.Face, r.Cx, r.Cy)))
        {
            double sx = 0, sy = 0, sz = 0, h = 0, big = 0, slope = 0, minW = double.MaxValue;
            var n = 0;
            var ratio = 0.0;
            foreach (var r in g)
            {
                var q = _terrain.CubeToSphere(r.Face, r.U, r.V);
                sx += q.X;
                sy += q.Y;
                sz += q.Z;
                h += r.Altitude;
                big = Math.Max(big, Model(r.Model).Asset.Size);
                slope = Math.Max(slope, r.SlopeDeg);
                minW = Math.Min(minW, r.Weight);
                ratio = r.DrawRatio;
                n++;
            }
            var len = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            h /= n;
            var rad = (_terrain.Radius + h) / len;
            result.Add(new PlanetRockCluster(g.Key.Face, g.Key.Cx, g.Key.Cy, sx * rad, sy * rad, sz * rad, h, n, big, slope, ratio, minW,
                Math.Asin(sz / len) * 180 / Math.PI, Math.Atan2(sy, sx) * 180 / Math.PI));
        }
        return [.. result];
    }
}
