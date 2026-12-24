namespace StarXelem.Services.Planet;

/// <summary>Cellules gagnantes utiles au calcul des rochers, par distribution, sur 4 octets chacune (cellule dans sa bande et face).</summary>
public sealed class PlanetCellSet
{
    // [distribution][bande]
    private readonly List<uint>?[][] _cells = Enumerable.Range(0, PlanetCellWinners.MaxDistributions).Select(_ => new List<uint>?[PlanetCellWinners.Bands]).ToArray();

    /// <summary>Nombre de cellules, toutes distributions confondues.</summary>
    public long Count => _cells.Sum(d => d.Sum(b => (long)(b?.Count ?? 0)));

    /// <summary>Une bande donnée n'est remplie que par un seul fil.</summary>
    internal void Add(int band, PlanetWinningCell c) =>
        (_cells[c.Distribution][band] ??= []).Add((uint)c.Face << PlanetCellWinners.CellBits | (uint)c.Key & ((1u << PlanetCellWinners.CellBits) - 1));

    /// <summary>Cellules gagnées par une distribution.</summary>
    public IEnumerable<PlanetWinningCell> Of(int distribution)
    {
        for (var band = 0; band < PlanetCellWinners.Bands; band++)
        {
            foreach (var c in _cells[distribution][band] ?? [])
            {
                var (cx, cy) = PlanetCellWinners.CellOf(band, c & ((1u << PlanetCellWinners.CellBits) - 1));
                yield return new PlanetWinningCell((byte)(c >> PlanetCellWinners.CellBits), cx, cy, (byte)distribution);
            }
        }
    }
}
