using System.Collections.Concurrent;
using System.Numerics;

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

/// <summary>Variante du calcul, pour la confiance : décalage de l'affleurement et du sol, pas de la pente, tuile et poids de la couche intermédiaire.</summary>
/// <param name="SlopeStep">Demi-pas des différences centrées de la pente, en mètres (2 par défaut).</param>
/// <param name="MediumTileSize">Taille de tuile de la couche intermédiaire, en mètres (rayon / 2¹⁴ par défaut).</param>
/// <param name="MediumScale">Poids de la couche intermédiaire (0 : sans couche).</param>
public sealed record PlanetRockVariant(string Name, double AggregateOffset = 0, double SoilOffset = 0, double SlopeStep = 2, double? MediumTileSize = null,
    double MediumScale = 1)
{
    public static readonly PlanetRockVariant Reference = new("référence");

    /// <summary>Les 9 variantes de la confiance ; les 7 premières (affleurement, sol, pente) comptent pour la confiance moyenne.</summary>
    public static readonly IReadOnlyList<PlanetRockVariant> Sensitivity =
    [
        new("affleurement +0,04", AggregateOffset: .04), new("affleurement −0,04", AggregateOffset: -.04),
        new("affleurement +0,08", AggregateOffset: .08), new("affleurement −0,08", AggregateOffset: -.08),
        new("sol +0,2 m", SoilOffset: .2), new("sol −0,2 m", SoilOffset: -.2), new("pente 4 m", SlopeStep: 4),
        new("tuile 32 m", MediumTileSize: 32), new("sans couche", MediumScale: 0),
    ];
}

/// <summary>Confiance d'un amas : résiste-t-il à de petites erreurs sur le terrain ?</summary>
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
/// Points candidats, choix du modèle et règle de la roche nue dans les cellules gagnantes d'une distribution, d'après le code du jeu
/// (LIVE 5.0.205.33738 : <c>FUN_142b11ce0</c>, <c>FUN_1429b1c20</c>, <c>0x142a4fc20</c>).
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
public sealed class PlanetRockPlacement
{
    /// <summary>Taille maximale des modèles ordinaires gardés dans une cellule gagnante (<c>DAT_14a311534</c>, 1 m).</summary>
    public const double ResourceGridMaxRockSize = 1.0;

    /// <summary>Taille de point sous laquelle un rocher reste permis sur sol (classe 3) par la règle de la roche nue.</summary>
    public const double BareRockMaxPointSize = 6.0;

    private const uint Golden = 0x9e3779b9;
    private const uint DrawXor = 0x632be5ab;

    /// <summary>Marge entre l'affleurement au centre de la cellule et celui de ses points.</summary>
    private const double CellPrefilterMargin = .34;

    /// <summary>Marge entre l'affleurement d'un point et celui que corrige la couche intermédiaire.</summary>
    private const double PointPrefilterMargin = .252;

    /// <summary>Tirage de la cellule, rapporté à son seuil, sous lequel la confiance peut être forte.</summary>
    private const double StrongMaxDrawRatio = .983;

    /// <summary>Bits des variantes d'affleurement, de sol et de pente : les 7 premières de <see cref="PlanetRockVariant.Sensitivity"/>.</summary>
    private const uint MediumConfidenceVariants = 0x7f;

    private readonly PlanetTerrain _terrain;
    private readonly PlanetTerrainData _data;
    private readonly double _tile;
    private readonly double _cell;
    private readonly double[][] _sizeProbabilities;
    private readonly Dictionary<int, PlanetRockModel> _byIndex;

    public PlanetRockPlacement(PlanetTerrain terrain, PlanetGeoCatalog catalog)
    {
        _terrain = terrain;
        _data = terrain.Data;
        _tile = 2 * terrain.Radius / (1 << 14);
        _cell = 2 * terrain.Radius / PlanetCellDraw.CellsPerSide;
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
            variant, variant.MediumTileSize ?? _terrain.MediumTileSize, bareRock);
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
                var sizeClass = Math.Clamp((int)((float)probs.Length * (float)a.AggregateSize), 0, probs.Length - 1);
                return new Candidate(m.Index, probs[sizeClass], 1 - Math.Cos(a.SlopeMinDeg * Math.PI / 180), 1 - Math.Cos(a.SlopeMaxDeg * Math.PI / 180),
                    a.AggregateSize, a.AggregateSizeMax, a.MaxSoilDepth);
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
                    && !(_terrain.Aggregate(_terrain.Context(_terrain.CubeToSphere(c.Face, (c.Cx + .5) * _cell, (c.Cy + .5) * _cell))) < limits[c.Distribution]);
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

    /// <summary>Rochers d'une cellule, ajoutés à <paramref name="output"/>.</summary>
    private void PlaceCell(DrawContext ctx, PlanetWinningCell c, List<PlanetRock> output, Scratch scratch)
    {
        if (!FindRocks(ctx, c, scratch, stopAtFirst: false, out var geology))
        {
            return;
        }
        var u24 = PlanetCellDraw.Mix(unchecked(PlanetCellDraw.CellHash(c.Cx, c.Cy) + 29u * (uint)ctx.Draw.Index)) >> 8;
        var ratio = u24 * PlanetCellDraw.N24 / PlanetCellDraw.LocalThreshold(ctx.Draw.Threshold, c.Cx, c.Cy, _cell, _terrain.Radius);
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
                Math.Acos(1 - p.Slope) * 180 / Math.PI, geology, p.Weight, ratio, p.KeepDraw, p.BareRock, withoutRule[i], withRule[i]));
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
        var center = _terrain.CubeToSphere(face, (cx + .5) * _cell, (cy + .5) * _cell);
        if (_terrain.Aggregate(_terrain.Context(center)) < ctx.CellPrefilter)
        {
            return false;
        }
        geology = _data.Geology[PlanetTerrain.ZoneIndex(center)];

        var ix = cx >> 4;
        var iy = cy >> 4;
        var t = PlanetCellDraw.Mix(PlanetCellDraw.CellHash(ix, iy));
        int px = cx & 15, py = cy & 15;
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
                    var seed = PlanetCellDraw.Mix(unchecked(h + 0x1d) ^ Golden) >> 8;
                    var keepDraw = PlanetCellDraw.U(unchecked(seed * 0x30u + 0x8b7u) ^ DrawXor);
                    if (keepDraw >= candidates.MaxWeight)
                    {
                        continue;
                    }
                    var jx = PlanetCellDraw.U(h ^ Golden);
                    var jy = PlanetCellDraw.U(unchecked(h + 0xd) ^ Golden);
                    var pu = ix * _tile + (qx + jx) * side;
                    var pv = iy * _tile + (qy + jy) * side;
                    if (Math.Floor(pu / _cell) != cx || Math.Floor(pv / _cell) != cy)
                    {
                        continue;
                    }
                    var p = new Point { Level = level, Qx = qx, Qy = qy, U = pu, V = pv, KeepDraw = keepDraw, BareRock = -1, KeptByRule = true };
                    if (!TryChooseModel(ref p, face, candidates.Models, seed, ctx, scratch.Tiles))
                    {
                        continue;
                    }
                    if (ctx.BareRock)
                    {
                        p.BareRock = BareRockType(face, pu, pv);
                        p.KeptByRule = p.BareRock == -1 || (p.BareRock == 3 && pointSize < BareRockMaxPointSize);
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
                carrying.Add((p.Level, p.Qx, p.Qy));
            }
        }
        foreach (var p in points)
        {
            if (rule && !p.KeptByRule)
            {
                keep.Add(false);
                continue;
            }
            int l = p.Level, x = p.Qx, y = p.Qy;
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

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Choisit le modèle au point et complète <paramref name="p"/>.</summary>
    /// <returns>Vrai si le point porte un rocher : tirage de conservation sous le poids du modèle choisi, et sol au-dessus de l'eau.</returns>
    private bool TryChooseModel(ref Point p, int face, Candidate[] models, uint seed, DrawContext ctx, MediumTileCache tiles)
    {
        var variant = ctx.Variant;
        var q = _terrain.CubeToSphere(face, p.U, p.V);
        var c = _terrain.Context(q);
        var ag = _terrain.Aggregate(c);
        if (ag < ctx.PointPrefilter)
        {
            return false;
        }
        p.Altitude = _terrain.GlobalAltitude(c) + _terrain.LocalAltitude(c);
        if (p.Altitude <= 0)
        {
            return false;
        }
        var layer = variant.MediumScale == 0 ? 0 : _terrain.MediumLayer(face, p.U, p.V, q, ctx.MediumTileSize, tiles) * variant.MediumScale;
        p.Aggregate = Math.Clamp(ag + .5 * Math.Clamp(layer, 0, 127) / 255 + variant.AggregateOffset, 0, 1);
        p.Soil = Math.Clamp(_terrain.SoilDepth(c) / 2 + .1 * 257 * layer / 65535, 0, 1) * 2 + variant.SoilOffset;
        p.Slope = _terrain.Slope(face, p.U, p.V, variant.SlopeStep);

        double total = 0;
        foreach (var m in models)
        {
            if (p.Slope > m.SlopeMax || p.Slope < m.SlopeMin)
            {
                continue;
            }
            var soilWeight = Math.Sqrt(Smooth((p.Soil - m.MaxSoilDepth) / (m.MaxSoilDepth / 2 - m.MaxSoilDepth)));
            var aggregateWeight = Math.Sqrt(Smooth((p.Aggregate - m.AggregateMin) / (1 - m.AggregateMin)) * Smooth((p.Aggregate - m.AggregateMax) / (1 - m.AggregateMax)));
            var w = (double)(Half)(m.SizeProbability * soilWeight * aggregateWeight);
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

    // ------------------------------------------------------------------ confiance

    /// <summary>
    /// Confiance de chaque cellule qui porte au moins un rocher sans la règle : le calcul est refait pour les 9 variantes de
    /// <see cref="PlanetRockVariant.Sensitivity"/>, sans la règle de la roche nue.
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
        Parallel.For(0, own.Length, options, () => new Scratch(), (i, _, scratch) =>
        {
            for (var v = 0; v < contexts.Length; v++)
            {
                if (contexts[v] is { } ctx && FindRocks(ctx, own[i], scratch, stopAtFirst: true, out var _))
                {
                    present[i] |= 1 << v;
                }
            }
            return scratch;
        }, _ => { });

        var result = new Dictionary<(byte, int, int), PlanetRockConfidence>(own.Length);
        for (var i = 0; i < own.Length; i++)
        {
            var key = (own[i].Face, own[i].Cx, own[i].Cy);
            var seven = BitOperations.PopCount((uint)present[i] & MediumConfidenceVariants);
            var all = present[i] == (1 << contexts.Length) - 1;
            result[key] = all && ratios[key] < StrongMaxDrawRatio ? PlanetRockConfidence.Strong : seven >= 5 ? PlanetRockConfidence.Medium : PlanetRockConfidence.Weak;
        }
        return result;
    }

    // ------------------------------------------------------------------ règle de la roche nue

    /// <summary>
    /// Classe de la règle de la roche nue au point (<c>0x142a4fc20 → 0x142ae2400 → 0x1429ecd30</c>) :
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

    /// <summary>Lecture bilinéaire répétée d'une texture de relief 2048 × 2048, poids arrondis au 1/256.</summary>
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
    /// Amas d'une liste de rochers : position = moyenne des directions × (rayon + altitude moyenne), plus gros modèle,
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
