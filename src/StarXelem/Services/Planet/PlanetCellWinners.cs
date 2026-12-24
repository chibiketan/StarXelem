namespace StarXelem.Services.Planet;

/// <summary>Cellule gagnée par une distribution, après les conditions de zone et le départage.</summary>
/// <param name="Face">Face du cube (0 à 5).</param>
/// <param name="Cx">Indice de la cellule en u.</param>
/// <param name="Cy">Indice de la cellule en v.</param>
/// <param name="Distribution">Rang global de la distribution gagnante.</param>
/// <param name="Contenders">Nombre de distributions qui gagnaient la cellule avant le départage (1 si aucune concurrence).</param>
public readonly record struct PlanetWinningCell(byte Face, int Cx, int Cy, byte Distribution, byte Contenders)
{
    /// <summary>Clé de la cellule, indépendante de la face (<see cref="PlanetCell.Key"/>).</summary>
    internal long Key => new PlanetCell(Cx, Cy, 0).Key;
}

/// <summary>Résultat de l'énumération des cellules gagnantes d'une planète.</summary>
public sealed class PlanetCellWinnersResult
{
    /// <summary>Cellules retenues, triées par face puis par clé de cellule.</summary>
    public required PlanetWinningCell[] Cells { get; init; }

    /// <summary>Par distribution : cellules sous le seuil (une face), puis gagnantes sur les six faces avant zone, puis dans la zone.</summary>
    public required IReadOnlyDictionary<int, (long Candidates, long Winners, long InZone)> Stats { get; init; }

    /// <summary>Cellules gagnées par plusieurs distributions.</summary>
    public long Contested { get; init; }

    /// <summary>Par distribution : cellules perdues au départage.</summary>
    public required IReadOnlyDictionary<int, long> LostToTieBreak { get; init; }
}

/// <summary>Cellules gagnantes utiles au calcul des rochers, par distribution, sur 4 octets chacune (cellule dans sa bande et face).</summary>
public sealed class PlanetCellSet
{
    // [distribution][bande]
    private readonly List<uint>?[][] _cells = Enumerable.Range(0, 32).Select(_ => new List<uint>?[PlanetCellWinners.Bands]).ToArray();

    /// <summary>Nombre de cellules, toutes distributions confondues.</summary>
    public long Count => _cells.Sum(d => d.Sum(b => (long)(b?.Count ?? 0)));

    /// <summary>Une bande donnée n'est remplie que par un seul fil.</summary>
    internal void Add(int band, PlanetWinningCell c) =>
        (_cells[c.Distribution][band] ??= []).Add((uint)c.Face << PlanetCellWinners.CellBits | (uint)c.Key & ((1u << PlanetCellWinners.CellBits) - 1));

    /// <summary>Cellules gagnées par une distribution (le nombre de concurrentes n'est pas gardé : il vaut 0).</summary>
    public IEnumerable<PlanetWinningCell> Of(int distribution)
    {
        for (var band = 0; band < PlanetCellWinners.Bands; band++)
        {
            foreach (var c in _cells[distribution][band] ?? [])
            {
                var (cx, cy) = PlanetCellWinners.CellOf(band, c & ((1u << PlanetCellWinners.CellBits) - 1));
                yield return new PlanetWinningCell((byte)(c >> PlanetCellWinners.CellBits), cx, cy, (byte)distribution, 0);
            }
        }
    }
}

/// <summary>
/// Cellules gagnantes des distributions liées à une géologie ou à un sol (annexe A du rapport, et <c>autour.py gagnantes</c>), et sur demande
/// des distributions Loose Rock :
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
            // pas de test de terre : l'altitude du centre de la cellule (> −8 m) en tient lieu, comme dans sadaryx.py
            return tags!.IsStagnantWaterAtCell(face, cx, cy);
        }
        var data = terrain.Data;
        var cellSize = 2 * terrain.Radius / PlanetCellDraw.CellsPerSide;
        var center = terrain.CubeToSphere(face, (cx + .5) * cellSize, (cy + .5) * cellSize);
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

    /// <summary>Bandes de lignes de cellules (10 bits de poids fort de l'indice en v) : triées et départagées une par une.</summary>
    internal const int Bands = 1 << BandBits;

    private const int BandBits = 10;

    /// <summary>Bits d'une cellule dans sa bande : 8 de v, 18 de u.</summary>
    internal const int CellBits = 36 - BandBits;

    private const uint CellMask = (1u << CellBits) - 1;

    /// <summary>Cellules gagnantes de la planète : toutes, soit 79 millions et plus de 1 Go pour Nyx I. Pour le calcul des rochers, voir <see cref="ComputeSet"/>.</summary>
    public static PlanetCellWinnersResult Compute(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws, IReadOnlyList<PlanetResourceZone> zones, Action<string>? log = null,
        PlanetBiomeTags? tags = null, CancellationToken cancellationToken = default)
    {
        var kept = new List<PlanetWinningCell>?[6 * Bands];
        var (stats, contested, lost) = Run(terrain, draws, zones, log, tags, (band, cell) => (kept[cell.Face * Bands + band] ??= []).Add(cell), cancellationToken);
        var all = new PlanetWinningCell[kept.Sum(p => (long)(p?.Count ?? 0))];
        var offset = 0;
        for (var i = 0; i < kept.Length; i++)
        {
            kept[i]?.CopyTo(all, offset);
            offset += kept[i]?.Count ?? 0;
            kept[i] = null;
        }
        return new PlanetCellWinnersResult { Cells = all, Stats = stats, Contested = contested, LostToTieBreak = lost };
    }

    /// <summary>Cellules gagnantes qui passent le filtre, rangées par distribution sur 4 octets chacune.</summary>
    /// <param name="keep">Filtre appliqué après le départage (<see cref="PlanetRockPlacement.CellFilter"/>).</param>
    public static PlanetCellSet ComputeSet(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws, IReadOnlyList<PlanetResourceZone> zones, PlanetBiomeTags? tags,
        Func<PlanetWinningCell, bool> keep, CancellationToken cancellationToken = default)
    {
        var set = new PlanetCellSet();
        Run(terrain, draws, zones, null, tags, (band, cell) =>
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
    private static (Dictionary<int, (long, long, long)> Stats, long Contested, Dictionary<int, long> Lost) Run(PlanetTerrain terrain, IReadOnlyList<PlanetDistributionDraw> draws,
        IReadOnlyList<PlanetResourceZone> zones, Action<string>? log, PlanetBiomeTags? tags, Action<int, PlanetWinningCell> emit, CancellationToken cancellationToken)
    {
        var radius = terrain.Radius;
        var cellSize = 2 * radius / PlanetCellDraw.CellsPerSide;
        var stats = new Dictionary<int, (long, long, long)>();
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };

        var lists = new System.Collections.Concurrent.ConcurrentBag<List<PlanetCell>>();
        var bands = new List<(byte Distribution, uint[] Cells)>[Bands];
        for (var i = 0; i < Bands; i++)
        {
            bands[i] = [];
        }
        foreach (var draw in draws.Where(d => d.IsGeology || d.IsSoil || (tags is not null && (IsLooseRockOnly(d) || IsStagnantWaterOnly(d) || IsGrassOnly(d)))))
        {
            var zone = zones.FirstOrDefault(z => ReferenceEquals(z.Distribution, draw.Distribution));
            if (zone is null && !draw.IsTagSet)
            {
                continue;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long candidates = 0, winners = 0, inZone = 0;
            PlanetCellDraw.ForEachBlock(draw.Index, draw.Threshold, () => new BandWriter(bands, (byte)draw.Index), (list, writer) =>
            {
                writer.Candidates += list.Count;
                foreach (var c in list)
                {
                    if (c.U24 * PlanetCellDraw.N24 >= PlanetCellDraw.LocalThreshold(draw.Threshold, c.Cx, c.Cy, cellSize, radius))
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
                        writer.InZone += System.Numerics.BitOperations.PopCount(faces);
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
            stats[draw.Index] = (candidates, winners * 6, inZone);
            log?.Invoke($"distribution {draw.Index} : tirage et zones {sw.Elapsed.TotalSeconds:F1} s");
        }

        lists.Clear();

        var swSort = System.Diagnostics.Stopwatch.StartNew();
        var lost = new long[32];
        long contested = 0;
        Parallel.For(0, Bands, options, () => (Keys: Array.Empty<long>(), Lost: new long[32], Contested: 0L, Group: new List<byte>(4)), (band, _, local) =>
        {
            // clé triable : cellule | rang de la distribution (5 bits) | faces gagnées (6 bits)
            var count = bands[band].Sum(p => p.Cells.Length);
            var keys = local.Keys.Length >= count ? local.Keys : new long[count + count / 4];
            var at = 0;
            foreach (var (distribution, cells) in bands[band])
            {
                foreach (var c in cells)
                {
                    keys[at++] = (long)(c & CellMask) << 11 | (long)distribution << 6 | c >> CellBits;
                }
            }
            bands[band] = [];
            Array.Sort(keys, 0, count);

            var group = local.Group;
            var ties = local.Contested;
            for (var a = 0; a < count;)
            {
                var cell = keys[a] >> 11;
                var b = a + 1;
                while (b < count && keys[b] >> 11 == cell)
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
                            group.Add((byte)(keys[k] >> 6 & 31));
                        }
                    }
                    if (group.Count == 0)
                    {
                        continue;
                    }
                    var best = TieBreak(cx, cy, group);
                    if (group.Count > 1)
                    {
                        ties++;
                        foreach (var i in group)
                        {
                            if (i != best)
                            {
                                local.Lost[i]++;
                            }
                        }
                    }
                    emit(band, new PlanetWinningCell((byte)f, cx, cy, best, (byte)group.Count));
                }
                a = b;
            }
            return (keys, local.Lost, ties, group);
        }, local =>
        {
            Interlocked.Add(ref contested, local.Contested);
            for (var i = 0; i < local.Lost.Length; i++)
            {
                Interlocked.Add(ref lost[i], local.Lost[i]);
            }
        });
        log?.Invoke($"tri et départage : {swSort.Elapsed.TotalSeconds:F1} s");
        return (stats, contested, Enumerable.Range(0, lost.Length).Where(i => lost[i] > 0).ToDictionary(i => i, i => lost[i]));
    }

    /// <summary>Indices d'une cellule à partir de sa bande et de son rang dans la bande.</summary>
    internal static (int Cx, int Cy) CellOf(int band, uint cell) =>
        ((int)(cell & ((1u << 18) - 1)) - PlanetCellDraw.HalfCells, (band << CellBits - 18 | (int)(cell >> 18)) - PlanetCellDraw.HalfCells);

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
