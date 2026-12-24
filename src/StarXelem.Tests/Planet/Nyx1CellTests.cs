using StarXelem.Services.Planet;
using static StarXelem.Tests.Planet.Nyx1Fixture;

namespace StarXelem.Tests.Planet;

/// <summary>Seuils et cellules gagnantes de Nyx I comparés aux scripts Python (<c>ri2.json</c>, <c>tags.json</c>, <c>autour.py</c>). Ignorés sans p4k.</summary>
public class Nyx1CellTests(Nyx1Fixture fx) : IClassFixture<Nyx1Fixture>
{
    private void RequireP4k() => Assert.SkipUnless(fx.Available, fx.SkipReason);

    [Fact]
    public void Seuils_des_26_distributions_egaux_au_bit_pres()
    {
        RequireP4k();

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var rows = ReadCsv("nyx1-ref-seuils.csv");
        Assert.Equal(26, draws.Count);
        Assert.Equal(rows.Count, draws.Count);
        foreach (var r in rows)
        {
            var i = int.Parse(r["index"]);
            Assert.Equal(PlanetAle.ParseKind(r["type"]), draws[i].Distribution.Kind);
            Assert.Equal(Num(r["seuil"]), draws[i].Threshold);
        }
    }

    /// <summary>Six régions de 21 km de côté : mêmes cellules et même distribution gagnante, départage compris (<c>autour.py gagnantes</c>).</summary>
    [Fact]
    public void Cellules_gagnantes_egales_a_autour_py()
    {
        RequireP4k();

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var res = PlanetCellWinners.Compute(fx.Terrain, draws, fx.Catalog.ResourceZones(fx.Ale));
        Assert.Equal(1_507_278, res.Stats[14].InZone);

        var lines = File.ReadAllLines(Nyx1Fixture.ReferencePath("nyx1-ref-cellules.csv")).Skip(1).Select(l => l.Split(';')).ToList();
        var expected = lines.Where(l => l[0] == "cell").Select(l => (int.Parse(l[1]), int.Parse(l[2]), int.Parse(l[3]), int.Parse(l[4]))).ToHashSet();
        var regions = lines.Where(l => l[0] == "region").Select(l => l.Skip(1).Select(int.Parse).ToArray()).ToList();
        Assert.Equal(6, regions.Count);
        foreach (var r in regions)
        {
            var mine = res.Cells.Where(c => c.Face == r[0] && c.Cx >= r[1] && c.Cx <= r[2] && c.Cy >= r[3] && c.Cy <= r[4])
                .Select(c => ((int)c.Face, c.Cx, c.Cy, (int)c.Distribution)).ToHashSet();
            var theirs = expected.Where(e => e.Item1 == r[0] && e.Item2 >= r[1] && e.Item2 <= r[2] && e.Item3 >= r[3] && e.Item3 <= r[4]).ToHashSet();
            Assert.True(theirs.SetEquals(mine), $"région face {r[0]} : Python {theirs.Count}, C# {mine.Count}");
        }
    }

    /// <summary>
    /// Étiquettes lues au coin de la tuile de 122 m : comptes de non-régression, et cellules des minerais Loose Rock vus en jeu (glacosite 15,
    /// feynmaline 17, béryl 21).
    /// </summary>
    [Fact]
    public void Cellules_a_etiquette_lues_au_coin_de_la_tuile()
    {
        RequireP4k();

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var tags = new PlanetBiomeTags(fx.Terrain, fx.Catalog);
        var res = PlanetCellWinners.Compute(fx.Terrain, draws, fx.Catalog.ResourceZones(fx.Ale), tags: tags);
        Assert.Equal([15, 16, 17, 21], draws.Where(PlanetCellWinners.IsLooseRockOnly).Select(d => d.Index));
        Assert.Equal([303_631, 303_789, 6_043, 111_134], new long[] { res.Stats[15].InZone, res.Stats[16].InZone, res.Stats[17].InZone, res.Stats[21].InZone });
        Assert.Equal(1_507_278, res.Stats[14].InZone);

        AssertCellNear(res, -199379.5, -552958.5, 809052.8, 15);
        Assert.True(tags.IsLooseRockAtCell(1, 24013, 18784)); // trois rochers de béryl vus le 2026-12-23
        // cellules d'essai restées vides : à 512 m et 874 m de Covalex Center R1YW67
        Assert.False(tags.IsLooseRockAtCell(4, 70513, 101356));
        Assert.False(tags.IsLooseRockAtCell(4, 70463, 101173));

        // eau stagnante : seul le sadaryx (20) est un minerai
        Assert.Equal([20], draws.Where(PlanetCellWinners.IsStagnantWaterOnly).Select(d => d.Index));
        Assert.Equal(448_050, res.Stats[20].Winners);
        Assert.Equal(1_539, res.Stats[20].InZone);
        AssertCellNear(res, -706311.6, -308941.7, 636936.4, 20);
        // amas de 51 et de 5 sadaryx prévus par la lecture au centre de la tuile, trouvés vides en jeu les 2026-12-19 et 2026-12-20
        Assert.False(tags.IsStagnantWaterAtCell(4, -33895, -94828));
        Assert.False(tags.IsStagnantWaterAtCell(5, -52284, -29469));
        // cellule du pouchweed vu en jeu (distribution 22, non stockée) : l'étiquette y est posée
        Assert.True(tags.IsStagnantWaterAtCell(4, -34858, -89497));

        // herbe : dolivine vue en zone humide les 2026-12-20 (13 cristaux) et 2026-12-24 (36), amas prévu trouvé vide en zone sèche le 2026-12-24
        Assert.Equal([18, 19], draws.Where(PlanetCellWinners.IsGrassOnly).Select(d => d.Index));
        AssertCellNear(res, -194635.1, -548822.7, 813145.1, 19);
        AssertCellNear(res, -694892.8, -694932.6, -197896.6, 19);
        Assert.False(tags.IsGrassPossibleAtCell(3, -118911, -42232));
    }

    /// <summary>Une cellule de la distribution donnée à une cellule près du point (repère de la planète, en m).</summary>
    private void AssertCellNear(PlanetCellWinnersResult res, double x, double y, double z, int distribution)
    {
        double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
        var (face, u, v) = ax >= ay && ax >= az ? (x >= 0 ? 0 : 1, y / ax, z / ax)
            : ay >= az ? (y >= 0 ? 2 : 3, x / ay, z / ay)
            : (z >= 0 ? 4 : 5, x / az, y / az);
        var cellSize = 2.0 / PlanetCellDraw.CellsPerSide;
        var cx = (int)Math.Floor(u / cellSize);
        var cy = (int)Math.Floor(v / cellSize);
        Assert.True(res.Cells.Any(c => c.Face == face && Math.Abs(c.Cx - cx) <= 1 && Math.Abs(c.Cy - cy) <= 1 && c.Distribution == distribution),
            $"aucune cellule de la distribution {distribution} près de la cellule {face}, {cx}, {cy}");
    }
}
