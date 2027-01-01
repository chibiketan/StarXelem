using System.Globalization;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Rochers du savrilium comparés à une liste figée (<c>nyx1-ref-savrilium-amas.csv</c>), et rochers vus en jeu. Ignorés sans p4k.
/// </summary>
/// <remarks>
/// Depuis le 2027-01-01 (sol global, palette et arrondis du jeu), la liste figée vient du C# lui-même : c'est une non-régression. Le portage du
/// placement avait été vérifié contre une liste calculée en Python (<c>ref_rochers.py</c>) ; le terrain l'est encore (<c>ref_terrain_jeu.py</c>).
/// Les listes antérieures au 2026-12-23 (<c>Documents/2026-12-19-nyx1-*.csv</c>) utilisaient la latitude exacte : elles sont fausses près de l'équateur.
/// </remarks>
[Collection(Nyx1Collection.Name)]
public class Nyx1RockTests(Nyx1Fixture fx)
{
    [Fact]
    public void Niveaux_des_points_deduits_des_tailles()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = fx.Draws;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        Assert.Equal([3, 4, 5, 6], placement.Levels(draws[14].Distribution));
        Assert.Equal([7, 8], placement.Levels(draws[20].Distribution));
        Assert.All(placement.Models, m => Assert.Equal(15, m.Length));
        Assert.Equal(15 * 2 + 6, placement.Models[2][6].Index);
    }

    [Fact]
    public void Liste_du_savrilium_reproduite_confiance_comprise()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = fx.Draws;
        var res = fx.WinnersWithoutTags;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var rocks = placement.Place(draws[14], res.Cells);
        Assert.Equal(0, placement.CountUnsupportedModels(draws[14].Distribution));

        var without = rocks.Where(r => r.WithoutRule).ToArray();
        var with = rocks.Where(r => r.WithRule).ToArray();
        Assert.Equal(39_908, without.Length);
        Assert.Equal(25_246, without.Select(r => (r.Face, r.Cx, r.Cy)).Distinct().Count());
        Assert.Equal(18_865, with.Length);
        var clusters = PlanetRockCluster.Group(placement, with);
        Assert.Equal(12_567, clusters.Length);
        var withoutCount = without.GroupBy(r => (r.Face, r.Cx, r.Cy)).ToDictionary(g => g.Key, g => g.Count());
        var confidence = placement.Confidence(draws[14], res.Cells, rocks);
        Assert.Equal(25_246, confidence.Count);

        var grid = clusters.GroupBy(c => Box(c.X, c.Y, c.Z)).ToDictionary(g => g.Key, g => g.ToList());
        var matched = new HashSet<PlanetRockCluster>();
        var unmatched = 0;
        foreach (var row in File.ReadLines(Nyx1Fixture.ReferencePath("nyx1-ref-savrilium-amas.csv")).Skip(1))
        {
            var cols = row.Split(';');
            var v = cols[..8].Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            var (bx, by, bz) = Box(v[0], v[1], v[2]);
            PlanetRockCluster? found = null;
            for (var i = -1; i <= 1 && found is null; i++)
            for (var j = -1; j <= 1 && found is null; j++)
            for (var k = -1; k <= 1 && found is null; k++)
            {
                found = grid.GetValueOrDefault((bx + i, by + j, bz + k))?.FirstOrDefault(c => Dist(c, v) <= .1);
            }
            if (found is null)
            {
                unmatched++;
                continue;
            }
            matched.Add(found);
            Assert.Equal((int)v[4], found.Rocks);
            Assert.InRange(found.BiggestModelSize - v[5], -.051, .051);
            Assert.InRange(found.Altitude - v[3], -.51, .51);
            Assert.InRange(found.SlopeDeg - v[6], -.51, .51);
            Assert.Equal((int)v[7], withoutCount[(found.Face, found.Cx, found.Cy)]);
            Assert.Equal(cols[8], confidence[(found.Face, found.Cx, found.Cy)] switch
            {
                PlanetRockConfidence.Strong => "forte",
                PlanetRockConfidence.Medium => "moyenne",
                _ => "faible",
            });
        }
        Assert.Equal(0, unmatched);
        Assert.Equal(clusters.Length, matched.Count);
    }

    /// <summary>
    /// Rochers constatés en jeu (LIVE 5.0.205) : présents à l'endroit calculé, ou absents. Les trois premiers sont près de l'équateur, où la
    /// latitude exacte donnait un résultat faux ; les autres avaient été trouvés avant la correction et doivent le rester.
    /// </summary>
    [Theory]
    [InlineData("titanium", -651333.3, -759392.8, 53746.2, 150, 1)] // titane de 1,65 SCU, position du joueur
    [InlineData("savrilium", -651877.7, -758359.4, 57905.2, 100, 0)] // savrilium annoncé par l'ancien calcul, introuvable
    [InlineData("aslarite", -652310.6, -758572.1, 53498.5, 130, 2)] // deux aslarites, à 1,3 km au cap 259° du titane
    [InlineData("savrilium", -303625.3, -240135.4, -923679.4, 2, 1)] // savrilium de 15,9 m, 24 SCU, trouvé le 2026-12-23
    [InlineData("savrilium", 842710.3, -62252.9, 535292.7, 60, 3)] // Rayari : trois à cinq vus selon le serveur
    [InlineData("savrilium", -971539.5, 244778.0, 66081.2, 60, 1)] // second savrilium de 15,9 m, 21 SCU, vu à 52,1 m du joueur le 2026-12-23
    [InlineData("gold", -977220.0, 179052.9, 140024.1, 60, 2)] // or vu à 41 m, au bord d'une géologie : absent avec la carte lue au pixel inférieur
    [InlineData("beryl", -977220.0, 179052.9, 140024.1, 60, 3)] // trois rochers de béryl vus à 41 m du même endroit
    [InlineData("sadaryx", -341563, -322204, 882909, 60, 3)] // trois sadaryx trouvés par des joueurs (2027-01-01) : manquait avec le sol global lu au demi-pixel
    [InlineData("sadaryx", -842841, -350728, 408189, 60, 3)] // trois vus : le troisième manquait avec les coordonnées des textures en simple précision
    [InlineData("sadaryx", 18063.4, 992098.8, -124189.1, 60, 0)] // amas de huit annoncé par l'ancien calcul, trouvé vide
    [InlineData("sadaryx", -818198.9, -433027.7, 378248.8, 60, 0)] // amas d'un rocher annoncé par l'ancien calcul, trouvé vide
    [InlineData("sadaryx", -706311.7, -308941.8, 636936.5, 60, 0)] // idem
    public void Rochers_vus_en_jeu(string mineral, double x, double y, double z, double distance, int rocks)
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = PlanetMineral.FromDraws(fx.Draws, fx.Catalog).Single(m => m.Key == mineral).Draws;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var radius = fx.Terrain.Radius;
        var (face, cx, cy) = fx.Terrain.Grid.CellAt(UnitVector.FromPosition(x, y, z));

        var zones = fx.Catalog.ResourceZones(fx.Ale);
        var tags = fx.Tags;
        var found = 0;
        foreach (var draw in draws)
        {
            var zone = zones.FirstOrDefault(z => ReferenceEquals(z.Distribution, draw.Distribution));
            var cells = from a in Enumerable.Range(cx - 25, 51)
                from b in Enumerable.Range(cy - 25, 51)
                where PlanetCellDraw.CellDraw(a, b, draw.Index) * PlanetCellDraw.DrawStep < PlanetCellDraw.LocalThreshold(draw.Threshold, a, b, fx.Terrain.Grid)
                where PlanetCellWinners.IsAllowedAt(fx.Terrain, draw, zone, tags, face, a, b)
                select new PlanetWinningCell((byte)face, a, b, (byte)draw.Index);
            found += placement.Place(draw, cells.ToArray()).Count(r =>
            {
                var p = fx.Terrain.CubeToSphere(r.Face, r.U, r.V);
                var h = radius + r.Altitude;
                return r.WithRule && PlanetMath.Distance(p.X * h, p.Y * h, p.Z * h, x, y, z) <= distance;
            });
        }
        Assert.Equal(rocks, found);
    }

    /// <summary>
    /// Le sol calculé passe au pied des 1 794 lieux de la carte, à l'équateur comme ailleurs : à 2 cm près en médiane
    /// (32 cm sans le relief de la couche intermédiaire, 2 à 3 m avec la latitude exacte).
    /// </summary>
    [Fact]
    public void Altitude_du_sol_aux_lieux_a_toutes_les_latitudes()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var errors = fx.Pois.Select(p =>
        {
            var r = PlanetMath.Length(p.X, p.Y, p.Z);
            var (face, u, v) = UnitVector.FromPosition(p.X, p.Y, p.Z).ToCube(fx.Terrain.Radius);
            return (Latitude: Math.Abs(Math.Asin(p.Z / r)) * 180 / Math.PI, Error: Math.Abs(r - fx.Terrain.Radius - fx.Terrain.GroundPoint(face, u, v).Altitude));
        }).ToArray();
        foreach (var (from, to) in new[] { (0, 23), (23, 30), (30, 90) })
        {
            var e = errors.Where(p => p.Latitude >= from && p.Latitude < to).Select(p => p.Error).Order().ToArray();
            Assert.True(e[e.Length / 2] < .03, $"latitudes {from} à {to}° : écart médian {e[e.Length / 2]:F2} m sur {e.Length} lieux");
        }
    }

    private static (long, long, long) Box(double x, double y, double z) => ((long)Math.Floor(x / 1000), (long)Math.Floor(y / 1000), (long)Math.Floor(z / 1000));

    private static double Dist(PlanetRockCluster c, double[] v) => PlanetMath.Distance(c.X, c.Y, c.Z, v[0], v[1], v[2]);
}
