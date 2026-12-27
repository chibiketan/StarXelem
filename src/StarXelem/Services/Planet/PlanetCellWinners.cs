using System.Collections.Concurrent;
using System.Numerics;

namespace StarXelem.Services.Planet;

/// <summary>
/// Cellules gagnantes des distributions liées à une géologie ou à un sol, et sur demande de celles qui dépendent d'une étiquette de biome :
/// tirage sous le seuil, cellule de la bonne géologie ou du bon sol, sous-zone entre début et fin (comprises), terre émergée ;
/// puis départage : la n-ième distribution gagnante remplace la précédente si <c>U(h + 0x3d1·i)·n &lt; 1</c>.
/// </summary>
/// <remarks>
/// Avec <c>tags</c>, les distributions à étiquette qui n'exigent que Loose Rock (n° 15, 16, 17 et 21 sur Nyx I) sont ajoutées :
/// cellule sur terre dont la tuile de 122 m porte l'étiquette (<see cref="PlanetBiomeTags.IsLooseRockAtCell"/>). Elles entrent dans
/// le départage comme les autres. Le sadaryx (eau stagnante, n° 20) aussi : <see cref="PlanetBiomeTags.IsStagnantWaterAtCell"/>.
/// La dolivine (herbe basse et haute, n° 18 et 19) est gardée là où il pleut assez pour l'herbe : <see cref="PlanetBiomeTags.IsGrassPossibleAtCell"/>.
/// Les autres étiquettes de végétation et les plantes (dont le pouchweed, n° 22) ne sont pas traitées, ni dans les cellules ni dans le départage.
/// </remarks>
public static class PlanetCellWinners
{
    public const uint TieBreakStep = 0x3d1;

    /// <summary>Distributions possibles sur une planète (26 sur Nyx I) : le rang est rangé sur 5 bits dans la clé de tri du départage.</summary>
    internal const int MaxDistributions = 1 << DistributionBits;

    private const int DistributionBits = 5;
    private const int FaceBits = 6;

    /// <summary>Bandes de lignes de cellules (10 bits de poids fort de l'indice en v) : triées et départagées une par une.</summary>
    internal const int Bands = 1 << BandBits;

    private const int BandBits = 10;

    /// <summary>Bits d'une cellule dans sa bande : 8 de v, 18 de u.</summary>
    internal const int CellBits = 36 - BandBits;

    /// <summary>Bits de l'indice en u.</summary>
    private const int ColumnBits = 18;

    private const uint CellMask = (1u << CellBits) - 1;

    /// <summary>Vrai pour une distribution à étiquette qui n'exige que Loose Rock.</summary>
    public static bool IsLooseRockOnly(PlanetDistributionDraw draw) => draw.IsTagSet && draw.Distribution.BiomeMask == (int)PlanetBiomeTag.LooseRock;

    /// <summary>Vrai pour un minerai (classe d'entité non nulle) qui n'exige que l'eau stagnante : le sadaryx (n° 20), pas le pouchweed (plante).</summary>
    public static bool IsStagnantWaterOnly(PlanetDistributionDraw draw) =>
        draw.IsTagSet && draw.Distribution.BiomeMask == (int)PlanetBiomeTag.StagnantWater && !draw.HasNullEntityClass;

    /// <summary>Vrai pour un minerai qui n'exige que l'herbe basse ou que l'herbe haute : la dolivine (n° 18 et 19).</summary>
    public static bool IsGrassOnly(PlanetDistributionDraw draw) =>
        draw.IsTagSet && draw.Distribution.BiomeMask is (int)PlanetBiomeTag.LowGrass or (int)PlanetBiomeTag.HighGrass && !draw.HasNullEntityClass;

    /// <summary>
    /// Conditions de lieu d'une distribution dans une cellule : terre, puis géologie ou sol au centre de la cellule, ou étiquette de sa tuile.
    /// </summary>
    /// <param name="zone">Zone de la distribution ; <c>null</c> pour une distribution à étiquette, qui demande <paramref name="tags"/>.</param>
    public static bool IsAllowedAt(PlanetTerrain terrain, PlanetDistributionDraw draw, PlanetResourceZone? zone, PlanetBiomeTags? tags, int face, int cx, int cy)
    {
        if (zone is null && IsStagnantWaterOnly(draw))
        {
            // pas de test de terre : l'altitude du centre de la cellule (> −8 m) en tient lieu
            return tags!.IsStagnantWaterAtCell(face, cx, cy);
        }
        var data = terrain.Data;
        var center = terrain.CellCenter(face, cx, cy);
        if (!data.Land[PlanetTerrain.LandIndex(center)])
        {
            return false;
        }
        if (zone is null)
        {
            return IsGrassOnly(draw) ? tags!.IsGrassPossibleAtCell(face, cx, cy) : tags!.IsLooseRockAtCell(face, cx, cy);
        }
        var idx = PlanetTerrain.ZoneIndex(center);
        var (map, sub) = zone.IsGeology ? (data.Geology, data.GeologySubZone) : (data.Soil, data.SoilSubZone);
        return map[idx] == zone.ZoneId && sub[idx] >= zone.Start && sub[idx] <= zone.End;
    }

    /// <summary>Cellules gagnantes de la planète : toutes, soit 79 millions et plus de 1 Go pour Nyx I. Pour le calcul des rochers, voir <see cref="ComputeSet"/>.</summary>
    public static PlanetCellWinnersResult Compute(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws, IReadOnlyList<PlanetResourceZone> zones,
        PlanetBiomeTags? tags = null, CancellationToken cancellationToken = default)
    {
        var kept = new List<PlanetWinningCell>?[6 * Bands];
        var stats = Run(terrain, draws, zones, tags, (band, cell) => (kept[cell.Face * Bands + band] ??= []).Add(cell), cancellationToken);
        var all = new PlanetWinningCell[kept.Sum(p => (long)(p?.Count ?? 0))];
        var offset = 0;
        for (var i = 0; i < kept.Length; i++)
        {
            kept[i]?.CopyTo(all, offset);
            offset += kept[i]?.Count ?? 0;
            kept[i] = null;
        }
        return new PlanetCellWinnersResult { Cells = all, Stats = stats };
    }

    /// <summary>Cellules gagnantes qui passent le filtre, rangées par distribution sur 4 octets chacune.</summary>
    /// <param name="keep">Filtre appliqué après le départage (<see cref="PlanetRockPlacement.CellFilter"/>).</param>
    public static PlanetCellSet ComputeSet(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws, IReadOnlyList<PlanetResourceZone> zones, PlanetBiomeTags? tags,
        Func<PlanetWinningCell, bool> keep, CancellationToken cancellationToken = default)
    {
        var set = new PlanetCellSet();
        Run(terrain, draws, zones, tags, (band, cell) =>
        {
            if (keep(cell))
            {
                set.Add(band, cell);
            }
        }, cancellationToken);
        return set;
    }

    /// <summary>
    /// Tirage, zones et départage. <paramref name="emit"/> reçoit chaque cellule gagnante avec sa bande : les bandes sont traitées en parallèle, mais une
    /// bande donnée l'est par un seul fil, dans l'ordre des cellules.
    /// </summary>
    /// <remarks>
    /// Une cellule candidate est testée dès son tirage sur les six faces, puis rangée sur 4 octets (cellule dans la bande, faces gagnées) dans la bande de sa
    /// distribution : les candidates hors zone ne sont jamais gardées. Chaque bande est libérée dès qu'elle est départagée.
    /// </remarks>
    /// <returns>Par distribution : cellules sous le seuil, gagnantes sur les six faces, puis dans la zone.</returns>
    private static Dictionary<int, (long, long, long)> Run(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws, IReadOnlyList<PlanetResourceZone> zones,
        PlanetBiomeTags? tags, Action<int, PlanetWinningCell> emit, CancellationToken cancellationToken)
    {
        if (draws.Any(d => d.Index >= MaxDistributions))
        {
            throw new NotSupportedException($"La planète a {draws.Max(d => d.Index) + 1} distributions de ressources, le calcul des rochers en gère {MaxDistributions} au plus.");
        }
        var stats = new Dictionary<int, (long, long, long)>();
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        var lists = new ConcurrentBag<List<PlanetCell>>();
        var bands = new List<(byte Distribution, uint[] Cells)>[Bands];
        for (var i = 0; i < Bands; i++)
        {
            bands[i] = [];
        }
        foreach (var draw in draws.Where(d => d.IsGeology || d.IsSoil || (tags is not null && (IsLooseRockOnly(d) || IsStagnantWaterOnly(d) || IsGrassOnly(d)))))
        {
            var zone = zones.FirstOrDefault(z => ReferenceEquals(z.Distribution, draw.Distribution));
            if (zone is not null || draw.IsTagSet)
            {
                stats[draw.Index] = CollectCandidates(terrain, draw, zone, tags, bands, lists, options);
            }
        }
        lists.Clear();

        Parallel.For(0, Bands, options, () => (Keys: Array.Empty<long>(), Group: new List<byte>(4)), (band, _, local) =>
        {
            var parts = bands[band];
            bands[band] = [];
            return (SettleBand(band, parts, local.Keys, local.Group, emit), local.Group);
        }, _ => { });
        return stats;
    }

    /// <summary>Tire les cellules d'une distribution et range dans les bandes celles qui sont dans sa zone sur au moins une face.</summary>
    /// <returns>Cellules sous le seuil, gagnantes sur les six faces, puis dans la zone.</returns>
    private static (long Candidates, long Winners, long InZone) CollectCandidates(PlanetTerrain terrain, PlanetDistributionDraw draw, PlanetResourceZone? zone,
        PlanetBiomeTags? tags, List<(byte Distribution, uint[] Cells)>[] bands, ConcurrentBag<List<PlanetCell>> lists, ParallelOptions options)
    {
        long candidates = 0, winners = 0, inZone = 0;
        PlanetCellDraw.ForEachBlock(draw.Index, draw.Threshold, () => new BandWriter(bands, (byte)draw.Index), (list, writer) =>
        {
            writer.Candidates += list.Count;
            foreach (var c in list)
            {
                if (c.U24 * PlanetCellDraw.DrawStep >= PlanetCellDraw.LocalThreshold(draw.Threshold, c.Cx, c.Cy, terrain.Grid))
                {
                    continue;
                }
                writer.Winners++;
                var faces = 0u;
                for (var f = 0; f < 6; f++)
                {
                    if (IsAllowedAt(terrain, draw, zone, tags, f, c.Cx, c.Cy))
                    {
                        faces |= 1u << f;
                    }
                }
                if (faces != 0)
                {
                    writer.InZone += BitOperations.PopCount(faces);
                    writer.Add(c.Key, faces);
                }
            }
        }, writer =>
        {
            writer.Flush();
            Interlocked.Add(ref candidates, writer.Candidates);
            Interlocked.Add(ref winners, writer.Winners);
            Interlocked.Add(ref inZone, writer.InZone);
        }, lists, options);
        return (candidates, winners * 6, inZone);
    }

    /// <summary>Trie les cellules d'une bande et départage les distributions qui ont gagné la même cellule sur la même face.</summary>
    /// <param name="keys">Tableau de travail, repris d'une bande à l'autre par le même fil.</param>
    /// <param name="group">Liste de travail, de même.</param>
    /// <returns>Le tableau de travail, agrandi s'il était trop petit.</returns>
    private static long[] SettleBand(int band, List<(byte Distribution, uint[] Cells)> parts, long[] keys, List<byte> group, Action<int, PlanetWinningCell> emit)
    {
        // clé triable : cellule | rang de la distribution (5 bits) | faces gagnées (6 bits)
        var count = parts.Sum(p => p.Cells.Length);
        if (keys.Length < count)
        {
            keys = new long[count + count / 4];
        }
        var at = 0;
        foreach (var (distribution, cells) in parts)
        {
            foreach (var c in cells)
            {
                keys[at++] = (long)(c & CellMask) << DistributionBits + FaceBits | (long)distribution << FaceBits | c >> CellBits;
            }
        }
        Array.Sort(keys, 0, count);

        for (var a = 0; a < count;)
        {
            var cell = keys[a] >> DistributionBits + FaceBits;
            var b = a + 1;
            while (b < count && keys[b] >> DistributionBits + FaceBits == cell)
            {
                b++;
            }
            var (cx, cy) = CellOf(band, (uint)cell);
            for (var f = 0; f < 6; f++)
            {
                group.Clear();
                for (var k = a; k < b; k++)
                {
                    if ((keys[k] >> f & 1) != 0)
                    {
                        group.Add((byte)(keys[k] >> FaceBits & MaxDistributions - 1));
                    }
                }
                if (group.Count > 0)
                {
                    emit(band, new PlanetWinningCell((byte)f, cx, cy, TieBreak(cx, cy, group)));
                }
            }
            a = b;
        }
        return keys;
    }

    /// <summary>Indices d'une cellule à partir de sa bande et de son rang dans la bande.</summary>
    internal static (int Cx, int Cy) CellOf(int band, uint cell) =>
        ((int)(cell & ((1u << ColumnBits) - 1)) - PlanetGrid.HalfCells, (band << CellBits - ColumnBits | (int)(cell >> ColumnBits)) - PlanetGrid.HalfCells);

    /// <summary>Range les cellules d'un fil dans les bandes, par petits blocs : cellule dans la bande (26 bits) et faces gagnées (6 bits).</summary>
    private sealed class BandWriter(List<(byte Distribution, uint[] Cells)>[] bands, byte distribution)
    {
        private const int BlockSize = 256;

        private readonly uint[]?[] _blocks = new uint[]?[Bands];
        private readonly int[] _counts = new int[Bands];

        public long Candidates;
        public long Winners;
        public long InZone;

        public void Add(long cellKey, uint faces)
        {
            var band = (int)(cellKey >> CellBits);
            var block = _blocks[band] ??= new uint[BlockSize];
            block[_counts[band]++] = faces << CellBits | (uint)cellKey & CellMask;
            if (_counts[band] == BlockSize)
            {
                Push(band, block);
                _blocks[band] = null;
                _counts[band] = 0;
            }
        }

        public void Flush()
        {
            for (var band = 0; band < Bands; band++)
            {
                if (_counts[band] > 0)
                {
                    Push(band, _blocks[band]![.._counts[band]]);
                }
                _blocks[band] = null;
                _counts[band] = 0;
            }
        }

        private void Push(int band, uint[] block)
        {
            var target = bands[band];
            lock (target)
            {
                target.Add((distribution, block));
            }
        }
    }

    /// <summary>Départage des distributions gagnantes d'une cellule, données dans l'ordre croissant des rangs.</summary>
    public static byte TieBreak(int cx, int cy, IReadOnlyList<byte> winners)
    {
        var h = PlanetCellDraw.CellHash(cx, cy);
        var best = winners[0];
        for (var n = 2; n <= winners.Count; n++)
        {
            var i = winners[n - 1];
            if (PlanetCellDraw.U(unchecked(h + TieBreakStep * i)) * n < 1)
            {
                best = i;
            }
        }
        return best;
    }
}
