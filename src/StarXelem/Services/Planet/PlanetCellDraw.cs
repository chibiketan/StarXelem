using System.Collections.Concurrent;

namespace StarXelem.Services.Planet;

/// <summary>Cellule de 7,63 m sur une face du cube : indices <c>(cx, cy)</c> de −2¹⁷ à 2¹⁷ − 1, et tirage <c>U·2²⁴</c>.</summary>
public readonly record struct PlanetCell(int Cx, int Cy, uint U24)
{
    /// <summary>Clé de tri et de comparaison (indépendante de la face).</summary>
    public long Key => ((long)(Cy + PlanetCellDraw.HalfCells) << 18) | (uint)(Cx + PlanetCellDraw.HalfCells);
}

/// <summary>
/// Tirage des cellules gagnantes (annexe A du rapport) : la distribution i gagne la cellule si
/// <c>U(cx·0x1f123bb5 + cy·0x05491333 + 29·i) &lt; p / (1 + r²)^1,5</c>, avec r² = (u² + v²) / R². Le numéro de face n'entre pas dans le
/// hachage : une énumération sert aux six faces.
/// </summary>
/// <remarks>
/// <para>
/// Au lieu d'essayer les 2³⁶ cellules d'une face (6,9·10¹⁰), on parcourt les valeurs de brassage sous le seuil
/// (<c>M(x) &lt; ⌈p·2²⁴⌉·2⁸</c>), on inverse le brassage pour obtenir x, puis on énumère les cellules telles que
/// <c>cx·A + cy·B ≡ x − 29·i (mod 2³²)</c> : elles forment un réseau de déterminant 2³², parcouru avec une base réduite (Gauss).
/// Le coût est proportionnel au nombre de cellules gagnantes. Le résultat est identique à l'énumération complète de <c>enum.c</c>.
/// </para>
/// <para>
/// Le test final reprend la formule de <c>savrilium.py</c> en double précision : <c>u24·2⁻²⁴ &lt; p / (1 + r²)^1,5</c>.
/// </para>
/// </remarks>
public static class PlanetCellDraw
{
    public const uint HashX = 0x1f123bb5;
    public const uint HashY = 0x05491333;
    public const uint Mix1 = 0x7feb352d;
    public const uint Mix2 = 0x846ca68b;

    /// <summary>Cellules par côté de face (2¹⁸).</summary>
    public const int CellsPerSide = 1 << 18;

    public const int HalfCells = 1 << 17;

    /// <summary>Côté d'une cellule pour un rayon de 1 000 km : 2 000 000 / 2¹⁸ = 7,62939453125 m.</summary>
    public const double CellSizeForRadius1e6 = 2e6 / CellsPerSide;

    public const double N24 = 1.0 / (1 << 24);

    private static readonly uint InvHashX = ModInverse(HashX);
    private static readonly uint InvMix1 = ModInverse(Mix1);
    private static readonly uint InvMix2 = ModInverse(Mix2);

    // base réduite du réseau {(cx, cy) : cx·A + cy·B ≡ 0 mod 2³²} et son inverse
    private static readonly (long X, long Y) LatU;
    private static readonly (long X, long Y) LatV;
    private static readonly double InvA, InvB, InvC, InvD;

    static PlanetCellDraw()
    {
        // (2³², 0) et (−B·A⁻¹ mod 2³², 1), réduits par la méthode de Gauss
        var r = unchecked((int)(0u - HashY * InvHashX));
        Int128 ux = 1L << 32, uy = 0, vx = r, vy = 1;
        while (true)
        {
            var nu = ux * ux + uy * uy;
            var nv = vx * vx + vy * vy;
            if (nv < nu)
            {
                (ux, uy, vx, vy) = (vx, vy, ux, uy);
                (nu, nv) = (nv, nu);
            }
            var dot = ux * vx + uy * vy;
            var m = (Int128)Math.Round((double)dot / (double)nu);
            if (m == 0)
            {
                break;
            }
            vx -= m * ux;
            vy -= m * uy;
        }
        LatU = ((long)ux, (long)uy);
        LatV = ((long)vx, (long)vy);
        double det = (double)LatU.X * LatV.Y - (double)LatV.X * LatU.Y;
        InvA = LatV.Y / det;
        InvB = -LatV.X / det;
        InvC = -LatU.Y / det;
        InvD = LatU.X / det;
    }

    /// <summary>Brassage du jeu : <c>x = (x>>16 ^ x)·0x7feb352d ; x = (x>>15 ^ x)·0x846ca68b ; x>>16 ^ x</c>.</summary>
    public static uint Mix(uint x)
    {
        unchecked
        {
            x = ((x >> 16) ^ x) * Mix1;
            x = ((x >> 15) ^ x) * Mix2;
            return (x >> 16) ^ x;
        }
    }

    /// <summary>Inverse de <see cref="Mix"/>.</summary>
    public static uint MixInverse(uint y)
    {
        unchecked
        {
            var x = y ^ (y >> 16);
            x *= InvMix2;
            x = x ^ (x >> 15) ^ (x >> 30);
            x *= InvMix1;
            return x ^ (x >> 16);
        }
    }

    /// <summary>Tirage uniforme : <c>(M(x) >> 8)·2⁻²⁴</c>.</summary>
    public static double U(uint x) => (Mix(x) >> 8) * N24;

    /// <summary>Hachage d'une cellule (sans le brassage).</summary>
    public static uint CellHash(int cx, int cy) => unchecked((uint)cx * HashX + (uint)cy * HashY);

    /// <summary>Seuil au centre de la cellule : <c>p / (1 + r²)^1,5</c>.</summary>
    public static double LocalThreshold(double p, int cx, int cy, double cellSize, double radius)
    {
        var x = (cx + .5) * cellSize;
        var y = (cy + .5) * cellSize;
        var r2 = (x * x + y * y) / (radius * radius);
        return p / Math.Pow(1 + r2, 1.5);
    }

    /// <summary>
    /// Cellules dont le tirage <c>U·2²⁴</c> est sous <c>⌈p·2²⁴⌉</c> (avant la correction de la déformation), triées par <see cref="PlanetCell.Key"/>.
    /// C'est le contenu de <c>sim/savr.bin</c> pour le savrilium.
    /// </summary>
    public static PlanetCell[] Candidates(int index, double p, bool sorted = true)
    {
        var limit = (uint)Math.Ceiling(p * (1 << 24));
        var maxMix = (ulong)limit << 8;
        var offset = unchecked(29u * (uint)index);
        var bag = new ConcurrentBag<List<PlanetCell>>();
        var chunk = 1UL << 16;
        var chunks = (long)((maxMix + chunk - 1) / chunk);
        Parallel.For(0L, chunks, () => new List<PlanetCell>(), (k, _, list) =>
        {
            var start = (ulong)k * chunk;
            var end = Math.Min(start + chunk, maxMix);
            for (var y = start; y < end; y++)
            {
                var c = unchecked(MixInverse((uint)y) - offset);
                Solutions(c, (uint)(y >> 8), list);
            }
            return list;
        }, bag.Add);
        var all = new PlanetCell[bag.Sum(l => l.Count)];
        var at = 0;
        foreach (var l in bag)
        {
            l.CopyTo(all, at);
            at += l.Count;
        }
        if (sorted)
        {
            var keys = new long[all.Length];
            for (var i = 0; i < all.Length; i++)
            {
                keys[i] = all[i].Key;
            }
            Array.Sort(keys, all);
        }
        return all;
    }

    /// <summary>
    /// Parcourt les mêmes cellules que <see cref="Candidates"/> sans les garder, par petits blocs et en parallèle : <paramref name="body"/> reçoit une
    /// liste réutilisée d'un appel à l'autre (ne pas la conserver) et l'état de son fil. L'ordre des cellules n'est pas défini.
    /// </summary>
    /// <param name="lists">Listes de travail à réutiliser d'une distribution à l'autre.</param>
    public static void ForEachBlock<TState>(int index, double p, Func<TState> init, Action<List<PlanetCell>, TState> body, Action<TState> done,
        ConcurrentBag<List<PlanetCell>> lists, ParallelOptions options)
    {
        var limit = (uint)Math.Ceiling(p * (1 << 24));
        var maxMix = (ulong)limit << 8;
        var offset = unchecked(29u * (uint)index);
        const ulong chunk = 1UL << 12;
        var chunks = (long)((maxMix + chunk - 1) / chunk);
        Parallel.For(0L, chunks, options, () => (List: lists.TryTake(out var list) ? list : [], State: init()), (k, _, local) =>
        {
            local.List.Clear();
            var start = (ulong)k * chunk;
            var end = Math.Min(start + chunk, maxMix);
            for (var y = start; y < end; y++)
            {
                Solutions(unchecked(MixInverse((uint)y) - offset), (uint)(y >> 8), local.List);
            }
            body(local.List, local.State);
            return local;
        }, local =>
        {
            lists.Add(local.List);
            done(local.State);
        });
    }

    /// <summary>Cellules gagnantes, sur toutes les faces à la fois (la déformation dépend seulement de <c>(cx, cy)</c>).</summary>
    public static PlanetCell[] Winners(int index, double p, double radius)
    {
        var cellSize = 2 * radius / CellsPerSide;
        return Candidates(index, p).Where(c => c.U24 * N24 < LocalThreshold(p, c.Cx, c.Cy, cellSize, radius)).ToArray();
    }

    /// <summary>
    /// Nombre de cellules gagnantes sans les garder (plantes : plusieurs centaines de millions par distribution).
    /// </summary>
    public static long CountWinners(int index, double p, double radius)
    {
        var cellSize = 2 * radius / CellsPerSide;
        var limit = (uint)Math.Ceiling(p * (1 << 24));
        var maxMix = (ulong)limit << 8;
        var offset = unchecked(29u * (uint)index);
        long total = 0;
        var chunk = 1UL << 16;
        var chunks = (long)((maxMix + chunk - 1) / chunk);
        Parallel.For(0L, chunks, () => (List: new List<PlanetCell>(64), Count: 0L), (k, _, s) =>
        {
            var start = (ulong)k * chunk;
            var end = Math.Min(start + chunk, maxMix);
            for (var y = start; y < end; y++)
            {
                s.List.Clear();
                Solutions(unchecked(MixInverse((uint)y) - offset), (uint)(y >> 8), s.List);
                foreach (var c in s.List)
                {
                    if (c.U24 * N24 < LocalThreshold(p, c.Cx, c.Cy, cellSize, radius))
                    {
                        s.Count++;
                    }
                }
            }
            return s;
        }, s => Interlocked.Add(ref total, s.Count));
        return total;
    }

    /// <summary>Ajoute à <paramref name="list"/> toutes les cellules de la face telles que <c>cx·A + cy·B ≡ c (mod 2³²)</c>.</summary>
    private static void Solutions(uint c, uint u24, List<PlanetCell> list)
    {
        // solution particulière (x0, 0), puis x0 + a·U + b·V dans [−2¹⁷, 2¹⁷)²
        long x0 = unchecked(c * InvHashX);
        const long lo = -HalfCells;
        const long hi = HalfCells - 1;
        double aMin = double.MaxValue, aMax = double.MinValue, bMin = double.MaxValue, bMax = double.MinValue;
        for (var corner = 0; corner < 4; corner++)
        {
            var px = (corner & 1) == 0 ? lo : hi;
            var py = (corner & 2) == 0 ? lo : hi;
            double dx = px - x0, dy = py;
            var a = InvA * dx + InvB * dy;
            var b = InvC * dx + InvD * dy;
            aMin = Math.Min(aMin, a);
            aMax = Math.Max(aMax, a);
            bMin = Math.Min(bMin, b);
            bMax = Math.Max(bMax, b);
        }
        for (var a = (long)Math.Floor(aMin) - 1; a <= (long)Math.Ceiling(aMax) + 1; a++)
        {
            var bx = x0 + a * LatU.X;
            var by = a * LatU.Y;
            for (var b = (long)Math.Floor(bMin) - 1; b <= (long)Math.Ceiling(bMax) + 1; b++)
            {
                var x = bx + b * LatV.X;
                var y = by + b * LatV.Y;
                if (x >= lo && x <= hi && y >= lo && y <= hi)
                {
                    list.Add(new PlanetCell((int)x, (int)y, u24));
                }
            }
        }
    }

    private static uint ModInverse(uint a)
    {
        unchecked
        {
            var inv = a;
            for (var i = 0; i < 5; i++)
            {
                inv *= 2 - a * inv;
            }
            return inv;
        }
    }
}
