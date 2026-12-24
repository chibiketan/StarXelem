using StarXelem.Services.Planet;

namespace StarXelem.Tests.Planet;

/// <summary>Tirage des cellules, sans p4k : inversion du brassage, comparaison à la force brute et à <c>sim/savr.bin</c>.</summary>
public class PlanetCellDrawTests
{
    /// <summary>Seuil du savrilium (distribution 14).</summary>
    private const double SavriliumP = 3.3330478794914124e-05;

    [Fact]
    public void Inverse_du_brassage()
    {
        var rnd = new Random(42);
        for (var i = 0; i < 100_000; i++)
        {
            var x = (uint)rnd.NextInt64(0, 1L << 32);
            Assert.Equal(x, PlanetCellDraw.MixInverse(PlanetCellDraw.Mix(x)));
        }
    }

    [Fact]
    public void Tirage_U_prend_les_24_bits_hauts()
    {
        Assert.Equal(0u, PlanetCellDraw.Mix(0));
        Assert.Equal(PlanetCellDraw.Mix(PlanetCellDraw.HashX) >> 8, (uint)(PlanetCellDraw.U(PlanetCellDraw.HashX) * (1 << 24)));
    }

    /// <summary>Même liste que l'essai de toutes les cellules, fait une fois pour toutes par un programme à part : nombre et sommes de contrôle.</summary>
    [Fact]
    public void Savrilium_identique_a_la_force_brute_de_enum_c()
    {
        var cells = PlanetCellDraw.Candidates(14, SavriliumP);
        Assert.Equal(2_294_005, cells.Length);
        Assert.Equal(-71_968_779L, cells.Sum(c => (long)c.Cx));
        Assert.Equal(6_719_468L, cells.Sum(c => (long)c.Cy));
        Assert.Equal(641_212_684L, cells.Sum(c => (long)c.U24));
        Assert.Equal(3_037_060_700_391L, cells.Sum(c => (long)c.Cx * c.Cy));
    }

    /// <summary>Dans des fenêtres de 1024², l'énumération inverse trouve exactement les cellules de la force brute.</summary>
    [Theory]
    [InlineData(3, 1e-4, -131072, -131072)]
    [InlineData(11, 1e-4, 130048, -512)]
    [InlineData(22, 1e-4, -20000, 77777)]
    public void Inversion_egale_la_force_brute_sur_une_fenetre(int index, double p, int x0, int y0)
    {
        const int side = 1024;
        var limit = (uint)Math.Ceiling(p * (1 << 24));
        var expected = new HashSet<(int, int, uint)>();
        for (var cy = y0; cy < y0 + side; cy++)
        {
            for (var cx = x0; cx < x0 + side; cx++)
            {
                var u24 = PlanetCellDraw.Mix(unchecked(PlanetCellDraw.CellHash(cx, cy) + 29u * (uint)index)) >> 8;
                if (u24 < limit)
                {
                    expected.Add((cx, cy, u24));
                }
            }
        }
        var found = PlanetCellDraw.Candidates(index, p, sorted: false)
            .Where(c => c.Cx >= x0 && c.Cx < x0 + side && c.Cy >= y0 && c.Cy < y0 + side)
            .Select(c => (c.Cx, c.Cy, c.U24)).ToHashSet();
        Assert.NotEmpty(expected);
        Assert.True(expected.SetEquals(found), $"force brute {expected.Count}, inversion {found.Count}");
    }

    [Fact]
    public void Departage_sans_concurrent_garde_la_distribution() => Assert.Equal(7, PlanetCellWinners.TieBreak(10, -3, [7]));
}
