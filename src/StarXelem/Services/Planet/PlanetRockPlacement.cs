using System.Collections.Concurrent;

namespace StarXelem.Services.Planet;

/// <summary>
/// Points candidats, choix du modèle et règle de la roche nue dans les cellules gagnantes d'une distribution, d'après le code du jeu
/// (LIVE 5.0.205.33738 : <c>FUN_142b11ce0</c>, <c>FUN_1429b1c20</c>, <c>0x142a4fc20</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Points.</b> Tuile de niveau 14 (122,07 m, 16 × 16 cellules) de hachage <c>T = M(ix·0x1f123bb5 + iy·0x05491333)</c>. Au niveau L, un point
/// par carré de 122,07 / 2^L m, numéroté <c>(4^L − 1)/3 + rang de Morton</c>. Un modèle de taille S ne peut naître que sur un point de taille
/// p = 2 × 122,07 / 2^L comprise entre S/2 et 2S : les niveaux se déduisent donc des tailles des modèles de la distribution.
/// Chaque point est ensuite recalé sur une grille de 16 cm (<see cref="PlanetSpawnLattice"/>), et c'est là que la cellule et le terrain sont lus.
/// </para>
/// <para>
/// <b>Choix du modèle.</b> Candidats : les modèles de la géologie de la cellule, dans l'ordre du fichier. Un modèle minable dont la taille est
/// dans la plage de la distribution part d'un poids 1. Les autres modèles de 1 m ou plus sont écartés (<c>w_Scattering_ResourceGridMaxRockSize</c>).
/// Les modèles ordinaires de moins de 1 m ne sont pas gérés (aucun sur Nyx I) : voir <see cref="CountUnsupportedModels"/>.
/// </para>
/// <para>
/// <b>Chaîne.</b> Dès qu'un point porte un rocher, les points plus fins de la même cellule sont abandonnés.
/// La règle de la roche nue s'applique avant la chaîne : elle donne une seconde liste (<see cref="PlanetRock.WithRule"/>).
/// </para>
/// <para>
/// <b>Préfiltres</b>, sur l'affleurement avant correction par la couche intermédiaire (elle ajoute au plus 0,25) : au centre de la cellule
/// ≥ affleurement minimal − 0,34, au point ≥ affleurement minimal − 0,252.
/// </para>
/// <para>
/// <b>Ordre des tests.</b> Le rocher existe si son tirage de conservation est sous le poids du modèle choisi, et ce poids ne dépasse jamais la probabilité
/// de sa classe de taille. Ce tirage ne dépend pas du terrain : il est fait en premier et écarte la plupart des points sans calculer d'altitude.
/// </para>
/// </remarks>
public sealed partial class PlanetRockPlacement
{
    /// <summary>Taille maximale des modèles ordinaires gardés dans une cellule gagnante (<c>DAT_14a311534</c>, 1 m).</summary>
    public const double ResourceGridMaxRockSize = 1.0;

    private const uint Golden = 0x9e3779b9;
    private const uint DrawXor = 0x632be5ab;

    /// <summary>Marge entre l'affleurement au centre de la cellule et celui de ses points.</summary>
    private const double CellPrefilterMargin = .34;

    /// <summary>Marge entre l'affleurement d'un point et celui que corrige la couche intermédiaire.</summary>
    private const double PointPrefilterMargin = .252;

    private readonly PlanetTerrain _terrain;
    private readonly PlanetTerrainData _data;
    private readonly PlanetGrid _grid;
    private readonly PlanetBareRockRule _bareRockRule;
    private readonly PlanetSpawnLattice _lattice;
    private readonly double[][] _sizeProbabilities;
    private readonly Dictionary<int, PlanetRockModel> _byIndex;

    public PlanetRockPlacement(PlanetTerrain terrain, PlanetGeoCatalog catalog)
    {
        _terrain = terrain;
        _data = terrain.Data;
        _grid = terrain.Grid;
        _bareRockRule = new PlanetBareRockRule(terrain);
        _lattice = new PlanetSpawnLattice(terrain);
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

    public PlanetTerrain Terrain => _terrain;

    /// <summary>Modèles de chaque géologie de la planète.</summary>
    public IReadOnlyList<PlanetRockModel[]> Models { get; }

    /// <summary>Nombre de cœurs utilisés par le calcul (−1 : tous). L'application en laisse un libre pour l'interface.</summary>
    public int MaxParallelism { get; init; } = -1;

    public PlanetRockModel Model(int index) => _byIndex[index];

    /// <summary>Le modèle porte la distribution : minable, et sa taille est dans la plage de la distribution (<c>FUN_142adf3b0</c>).</summary>
    public static bool Carries(PlanetGeoAsset a, PlanetDistribution d) =>
        a.IsMineable && d.AssetSizeMin <= a.Size && a.Size <= d.AssetSizeMax;

    /// <summary>
    /// Modèles que le jeu garde en plus des minables dans les cellules de la distribution (moins de 1 m, ni couvre-sol ni porteurs) et que ce calcul
    /// ignore. Aucun sur Nyx I ; s'il en apparaît, le choix du modèle n'est plus fidèle.
    /// </summary>
    public int CountUnsupportedModels(PlanetDistribution d) =>
        Models.SelectMany(m => m).Count(m => !Carries(m.Asset, d) && m.Asset is { Size: < ResourceGridMaxRockSize, GroundCover: false });

    /// <summary>Taille d'un point du niveau <paramref name="level"/> : deux fois le côté de son carré.</summary>
    public double PointSize(int level) => 2 * _grid.TileSize / Math.Pow(2, level);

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
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = MaxParallelism };
        Parallel.ForEach(cells.Where(c => c.Distribution == draw.Index), options, () => (List: new List<PlanetRock>(), Scratch: new Scratch()),
            (c, _, local) =>
            {
                PlaceCell(ctx, c, local.List, local.Scratch);
                return local;
            },
            local => bag.Add(local.List));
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
        var candidates = Models.Select((_, geology) => levels.Select(l => Candidates(draw.Distribution, geology, l)).ToArray()).ToArray();
        return new DrawContext(draw, levels, candidates, minAggregate - CellPrefilterMargin, minAggregate - PointPrefilterMargin - Math.Max(variant.AggregateOffset, 0),
            variant, variant.MediumTileSize ?? _grid.MediumTileSize, bareRock);
    }

    /// <summary>Modèles de la géologie qui portent la distribution et peuvent naître sur un point de ce niveau, dans l'ordre du fichier.</summary>
    private CandidateSet Candidates(PlanetDistribution d, int geology, int level)
    {
        var pointSize = PointSize(level);
        var probs = _sizeProbabilities[geology];
        var models = Models[geology].Where(m => Carries(m.Asset, d) && m.Asset.Size <= 2 * pointSize && m.Asset.Size >= pointSize * .5)
            .Select(m =>
            {
                var a = m.Asset;
                return new Candidate(m.Index, probs[PlanetMath.SizeClass(probs.Length, a.AggregateSize)], PlanetMath.SlopeFromDegrees(a.SlopeMinDeg),
                    PlanetMath.SlopeFromDegrees(a.SlopeMaxDeg), a.AggregateSize, a.AggregateSizeMax, a.MaxSoilDepth);
            }).ToArray();
        // demi-précision suivante : le plafond reste vrai même si l'arrondi du poids tombe juste au-dessus de la probabilité
        var maxWeight = models.Length == 0 ? 0 : (double)Half.BitIncrement((Half)models.Max(m => m.SizeProbability));
        return new CandidateSet(models, maxWeight);
    }

    /// <summary>
    /// Mémoire de travail d'un fil, réutilisée d'une cellule à l'autre : une cellule de glacosite a jusqu'à 340 points, et en créer les listes à chaque fois
    /// faisait monter le calcul à plus de 16 Go.
    /// </summary>
    private sealed class Scratch
    {
        /// <summary>Points de la cellule qui portent un rocher, du niveau le plus grossier au plus fin.</summary>
        public readonly List<Point> Points = [];
        public readonly HashSet<(int, int, int)> Carrying = [];
        public readonly List<bool> WithoutRule = [];
        public readonly List<bool> WithRule = [];
        public readonly MediumTileCache Tiles = new();
        private (int Face, int X, int Y) _frameTile = (-1, 0, 0);
        private PlanetSpawnLattice.TileFrame _frame;

        /// <summary>Repère de recalage de la tuile, gardé tant que les points demandés sont dans la même tuile.</summary>
        public ref readonly PlanetSpawnLattice.TileFrame Frame(PlanetSpawnLattice lattice, int face, int tileX, int tileY)
        {
            if (_frameTile != (face, tileX, tileY))
            {
                _frame = lattice.Frame(face, tileX, tileY);
                _frameTile = (face, tileX, tileY);
            }
            return ref _frame;
        }
    }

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
                    && !(_terrain.Aggregate(_terrain.Context(_terrain.CellCenter(c.Face, c.Cx, c.Cy))) < limits[c.Distribution]);
    }

    /// <summary>Ce que le choix du modèle lit d'un modèle à chaque point ; les pentes sont en 1 − cos(angle), comme <see cref="PlanetTerrain.Slope"/>.</summary>
    private readonly record struct Candidate(int Index, double SizeProbability, double SlopeMin, double SlopeMax, double AggregateMin, double AggregateMax,
        double MaxSoilDepth);

    /// <param name="MaxWeight">Plafond du poids des modèles : un point dont le tirage de conservation l'atteint reste vide.</param>
    private sealed record CandidateSet(Candidate[] Models, double MaxWeight);

    /// <param name="Candidates">Modèles possibles, par géologie puis par rang dans <paramref name="Levels"/>.</param>
    private sealed record DrawContext(PlanetDistributionDraw Draw, int[] Levels, CandidateSet[][] Candidates, double CellPrefilter, double PointPrefilter,
        PlanetRockVariant Variant, double MediumTileSize, bool BareRock);

    private struct Point
    {
        public int Level;
        public int SquareX;
        public int SquareY;
        public double U;
        public double V;
        public int Model;
        public double Weight;
        public double Altitude;
        public double Aggregate;
        public double Soil;
        public double Slope;
        public double KeepDraw;
        public uint Seed;
        public sbyte BareRock;
        public bool KeptByRule;
    }

    /// <summary>Rochers d'une cellule, ajoutés à <paramref name="output"/>.</summary>
    private void PlaceCell(DrawContext ctx, PlanetWinningCell c, List<PlanetRock> output, Scratch scratch)
    {
        if (!FindRocks(ctx, c, scratch, stopAtFirst: false, out var geology))
        {
            return;
        }
        var ratio = PlanetCellDraw.CellDraw(c.Cx, c.Cy, ctx.Draw.Index) * PlanetCellDraw.DrawStep / PlanetCellDraw.LocalThreshold(ctx.Draw.Threshold, c.Cx, c.Cy, _grid);
        var points = scratch.Points;
        var withoutRule = scratch.WithoutRule;
        var withRule = scratch.WithRule;
        Chain(points, ctx.Levels[0], false, scratch.Carrying, withoutRule);
        Chain(points, ctx.Levels[0], true, scratch.Carrying, withRule);
        for (var i = 0; i < points.Count; i++)
        {
            if (!withoutRule[i] && !withRule[i])
            {
                continue;
            }
            var p = points[i];
            output.Add(new PlanetRock(c.Face, c.Cx, c.Cy, p.U, p.V, p.Altitude, p.Model, (byte)p.Level, p.Aggregate, p.Soil,
                PlanetMath.DegreesFromSlope(p.Slope), geology, p.Weight, ratio, p.KeepDraw, p.Seed, p.BareRock, withoutRule[i], withRule[i]));
        }
    }

    /// <summary>Cherche les points de la cellule qui portent un rocher et les range dans <see cref="Scratch.Points"/>.</summary>
    /// <param name="stopAtFirst">S'arrêter au premier : suffit pour savoir si la cellule porte un rocher.</param>
    /// <returns>Vrai si la cellule porte au moins un rocher.</returns>
    private bool FindRocks(DrawContext ctx, PlanetWinningCell c, Scratch scratch, bool stopAtFirst, out byte geology)
    {
        var points = scratch.Points;
        points.Clear();
        geology = 0;
        int face = c.Face, cx = c.Cx, cy = c.Cy;
        var center = _terrain.CellCenter(face, cx, cy);
        if (_terrain.Aggregate(_terrain.Context(center)) < ctx.CellPrefilter)
        {
            return false;
        }
        geology = _data.Geology[PlanetTerrain.ZoneIndex(center)];

        // le recalage peut faire entrer dans la cellule un point né juste à côté, même dans une autre tuile : carrés et marges en coordonnées de la face, sans en sortir
        double minU = cx * _grid.CellSize - PlanetSpawnLattice.MaxShift, maxU = (cx + 1) * _grid.CellSize + PlanetSpawnLattice.MaxShift;
        double minV = cy * _grid.CellSize - PlanetSpawnLattice.MaxShift, maxV = (cy + 1) * _grid.CellSize + PlanetSpawnLattice.MaxShift;
        for (var l = 0; l < ctx.Levels.Length; l++)
        {
            var candidates = ctx.Candidates[geology][l];
            if (candidates.Models.Length == 0)
            {
                continue;
            }
            var level = ctx.Levels[l];
            var pointSize = PointSize(level);
            var side = pointSize / 2;
            var mask = (1 << level) - 1;
            var edge = PlanetGrid.TilesPerSide / 2 << level;
            int firstX = Math.Max((int)Math.Floor(minU / side), -edge), lastX = Math.Min((int)Math.Floor(maxU / side), edge - 1);
            int firstY = Math.Max((int)Math.Floor(minV / side), -edge), lastY = Math.Min((int)Math.Floor(maxV / side), edge - 1);
            for (var squareY = firstY; squareY <= lastY; squareY++)
            {
                for (var squareX = firstX; squareX <= lastX; squareX++)
                {
                    int tileX = squareX >> level, tileY = squareY >> level;
                    var t = PlanetCellDraw.Mix(PlanetCellDraw.CellHash(tileX, tileY));
                    var idx = ((1L << (2 * level)) - 1) / 3 + Morton(squareX & mask, squareY & mask, level);
                    var h = PlanetCellDraw.Mix(unchecked((uint)idx + t * Golden));
                    var seed = PlanetCellDraw.Mix(unchecked(h + 0x1d) ^ Golden) >> 8;
                    var keepDraw = PlanetCellDraw.U(unchecked(seed * 0x30u + 0x8b7u) ^ DrawXor);
                    if (keepDraw >= candidates.MaxWeight)
                    {
                        continue;
                    }
                    var pu = (squareX + PlanetCellDraw.U(h ^ Golden)) * side;
                    var pv = (squareY + PlanetCellDraw.U(unchecked(h + 0xd) ^ Golden)) * side;
                    if (pu < minU || pu > maxU || pv < minV || pv > maxV)
                    {
                        continue;
                    }
                    (pu, pv) = scratch.Frame(_lattice, face, tileX, tileY).Snap(pu, pv);
                    if (_grid.SpawnCell(pu) != cx || _grid.SpawnCell(pv) != cy)
                    {
                        continue;
                    }
                    var p = new Point
                    {
                        Level = level, SquareX = squareX, SquareY = squareY, U = pu, V = pv, KeepDraw = keepDraw, Seed = seed, BareRock = PlanetBareRockRule.NotTested, KeptByRule = true,
                    };
                    if (!TryChooseModel(ref p, face, candidates.Models, seed, ctx, scratch.Tiles))
                    {
                        continue;
                    }
                    if (ctx.BareRock)
                    {
                        p.BareRock = _bareRockRule.Classify(face, pu, pv, scratch.Tiles);
                        p.KeptByRule = PlanetBareRockRule.IsKept(p.BareRock, pointSize);
                    }
                    points.Add(p);
                    if (stopAtFirst)
                    {
                        return true;
                    }
                }
            }
        }
        return points.Count > 0;
    }

    /// <summary>Chaîne : un point qui porte un rocher abandonne les points plus fins de la même cellule.</summary>
    /// <param name="points">Points qui portent un rocher.</param>
    /// <param name="firstLevel">Niveau le plus grossier de la distribution.</param>
    /// <param name="rule">Appliquer d'abord la règle de la roche nue.</param>
    /// <param name="keep">Résultat : un booléen par point.</param>
    private static void Chain(List<Point> points, int firstLevel, bool rule, HashSet<(int, int, int)> carrying, List<bool> keep)
    {
        carrying.Clear();
        keep.Clear();
        foreach (var p in points)
        {
            if (!rule || p.KeptByRule)
            {
                carrying.Add((p.Level, p.SquareX, p.SquareY));
            }
        }
        foreach (var p in points)
        {
            if (rule && !p.KeptByRule)
            {
                keep.Add(false);
                continue;
            }
            int l = p.Level, x = p.SquareX, y = p.SquareY;
            var blocked = false;
            while (l > firstLevel && !blocked)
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

    /// <summary>Choisit le modèle au point et complète <paramref name="p"/>.</summary>
    /// <returns>Vrai si le point porte un rocher : tirage de conservation sous le poids du modèle choisi, et sol au-dessus de l'eau.</returns>
    private bool TryChooseModel(ref Point p, int face, Candidate[] models, uint seed, DrawContext ctx, MediumTileCache tiles)
    {
        var variant = ctx.Variant;
        var q = _terrain.CubeToSphere(face, p.U, p.V);
        var c = _terrain.PointContext(q);
        var ag = _terrain.Aggregate(c);
        if (ag < ctx.PointPrefilter)
        {
            return false;
        }
        // le relief, mesuré plus bas, peut relever un point juste sous le niveau de la mer
        if (_terrain.GlobalAltitude(c) + _terrain.LocalAltitude(c) <= -PlanetTerrain.MediumReliefAmplitude)
        {
            return false;
        }
        var layer = variant.MediumScale == 0 ? 0 : _terrain.MediumLayer(face, p.U, p.V, q, ctx.MediumTileSize, tiles) * variant.MediumScale;
        p.Aggregate = PlanetTerrain.AddLayerToAggregate(ag, layer, variant.AggregateOffset);
        p.Soil = PlanetTerrain.AddLayerToSoil(_terrain.SoilDepth(c), layer) + variant.SoilOffset;

        // l'inclinaison du sol coûte cher à mesurer : seulement si un modèle au moins passe le tirage
        Span<double> weights = stackalloc double[models.Length];
        var best = 0.0;
        for (var i = 0; i < models.Length; i++)
        {
            weights[i] = ModelWeight(models[i], p.Soil, p.Aggregate);
            best = Math.Max(best, weights[i]);
        }
        if (p.KeepDraw >= best)
        {
            return false;
        }
        var ground = _terrain.GroundPoint(face, p.U, p.V, tiles);
        p.Altitude = ground.Altitude;
        if (p.Altitude <= 0)
        {
            return false;
        }
        p.Slope = variant.SlopeStep is { } step ? _terrain.Slope(face, p.U, p.V, step) : ground.Slope;

        double total = 0;
        for (var i = 0; i < models.Length; i++)
        {
            var m = models[i];
            if (p.Slope > m.SlopeMax || p.Slope < m.SlopeMin)
            {
                continue;
            }
            var w = weights[i];
            total += w;
            var x = PlanetCellDraw.U(unchecked(seed * 0x32bu + 0x13u + (uint)m.Index * 0x25u) ^ DrawXor);
            if (w > 0 && x * total < w)
            {
                p.Model = m.Index;
                p.Weight = w;
            }
        }
        return p.KeepDraw < p.Weight;
    }

    /// <summary>Poids d'un modèle au point, d'après le sol et l'affleurement (la pente l'annule ou non), arrondi en demi-précision comme le jeu.</summary>
    private static double ModelWeight(Candidate m, double soil, double aggregate)
    {
        var soilWeight = Math.Sqrt(PlanetMath.Smooth((soil - m.MaxSoilDepth) / (m.MaxSoilDepth / 2 - m.MaxSoilDepth)));
        var aggregateWeight = Math.Sqrt(PlanetMath.Smooth((aggregate - m.AggregateMin) / (1 - m.AggregateMin))
                                        * PlanetMath.Smooth((aggregate - m.AggregateMax) / (1 - m.AggregateMax)));
        return (double)(Half)(m.SizeProbability * soilWeight * aggregateWeight);
    }
}
