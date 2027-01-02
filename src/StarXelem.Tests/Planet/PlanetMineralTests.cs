using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>Liste des minerais calculés par l'écran carte. Ignoré sans p4k.</summary>
[Collection(Nyx1Collection.Name)]
public class PlanetMineralTests(Nyx1Fixture fx)
{
    [Fact]
    public void Dix_neuf_minerais_regroupes_par_ressource()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = fx.Draws;
        var minerals = PlanetMineral.FromDraws(draws, fx.Catalog);
        Assert.Equal(19, minerals.Count);
        Assert.Equal(minerals.Count, minerals.Select(m => m.Key).Distinct().Count());
        Assert.Equal(2, minerals.Single(m => m.Key == "gold").Draws.Count);
        Assert.Equal(2, minerals.Single(m => m.Key == "dolivine").Draws.Count);
        Assert.Equal(14, Assert.Single(minerals.Single(m => m.Key == "savrilium").Draws).Index);
        Assert.DoesNotContain(minerals, m => m.Key is "pouchweed" or "gatalafungus" or "heart_of_woods" or "sunset_berry");
    }

    [Fact]
    public async Task Signatures_de_Nyx_I_lues_dans_le_p4k()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var extractor = new Services.Mining.MineralSignatureExtractor(fx.P4k, NullLogger<Services.Mining.MineralSignatureExtractor>.Instance);
        var rocks = await extractor.ExtractRocksAsync(TestContext.Current.CancellationToken);
        var draws = fx.Draws;
        var minerals = PlanetMineral.FromDraws(draws, fx.Catalog);
        var infos = PlanetRockSignatures.Pick(rocks, minerals.Select(m => m.Key)).ToDictionary(i => i.Key, i => i.Signature);

        // valeurs relevées en jeu ou dans le rapport du 2026-12-19 (§ 2)
        Assert.Equal(19, infos.Count);
        Assert.Equal(1600, infos["savrilium"]);
        Assert.Equal(1950, infos["torite"]);
        Assert.Equal(1782, infos["gold"]);
        Assert.Equal(2142, infos["aluminum"]);
        Assert.Equal(3000, infos["aphorite"]);
        Assert.Equal(4000, infos["glacosite"]);
    }

    [Fact]
    public void Calcul_du_savrilium_par_l_ecran_carte()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        // mêmes chiffres que Nyx1RockTests, par le chemin du service de calcul
        var draws = fx.Draws;
        var res = fx.Winners;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var savrilium = PlanetMineral.FromDraws(draws, fx.Catalog).Single(m => m.Key == "savrilium");
        var version = new PlanetGameVersion("test", "test");

        var (record, clusters) = PlanetRockComputeService.ComputeMineral(placement, res.Cells, savrilium, version, CancellationToken.None);
        Assert.Equal(PlanetMineralStatus.Done, record.Status);
        Assert.Equal(39_908, record.Rocks);
        Assert.Equal(25_246, record.Clusters);
        Assert.Equal(39_908, clusters.Sum(c => c.Rocks));
        Assert.Equal(18_865, clusters.Sum(c => c.RocksWithRule));
        Assert.Equal(clusters.Count, clusters.Select(c => (c.Face, c.Cx, c.Cy)).Distinct().Count());
        Assert.All(clusters, c => Assert.Equal(c.Rocks, c.Models.Count));

        // le filtre appliqué dès le départage par le service de calcul n'enlève aucun rocher
        var kept = res.Cells.Where(placement.CellFilter(savrilium.Draws)).ToArray();
        Assert.All(kept, c => Assert.Equal(savrilium.Draws[0].Index, c.Distribution));
        Assert.True(kept.Length < res.Cells.Count(c => c.Distribution == savrilium.Draws[0].Index), $"{kept.Length} cellules gardées : le filtre n'écarte rien");
        var filtered = PlanetRockComputeService.ComputeMineral(placement, kept, savrilium, version, CancellationToken.None);
        Assert.Equal(record.Rocks, filtered.Record.Rocks);
        Assert.Equal(clusters.Select(c => (c.Face, c.Cx, c.Cy, c.Rocks, c.RocksWithRule, c.Confidence)), filtered.Clusters.Select(c => (c.Face, c.Cx, c.Cy, c.Rocks, c.RocksWithRule, c.Confidence)));
    }

    /// <summary>Dolivine : les deux amas vus en jeu sont dans la liste, celui de la zone sèche trouvé vide le 2026-12-24 n'y est pas.</summary>
    [Fact]
    public void Calcul_de_la_dolivine_par_l_ecran_carte()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = fx.Draws;
        var res = fx.Winners;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var dolivine = PlanetMineral.FromDraws(draws, fx.Catalog).Single(m => m.Key == "dolivine");
        // seulement autour des trois points : la planète entière demande 50 s
        (double X, double Y, double Z)[] points = [(-694892.4, -694944.0, -197908.9), (-194639.6, -548831.0, 813142.5), (-654880.6, -721858.1, -232583.2)];
        var cellSize = fx.Terrain.Grid.CellSize;
        var cells = res.Cells.Where(placement.CellFilter(dolivine.Draws)).Where(c =>
        {
            var q = fx.Terrain.CubeToSphere(c.Face, (c.Cx + .5) * cellSize, (c.Cy + .5) * cellSize);
            var r = fx.Terrain.Radius;
            return points.Any(p => PlanetMath.Distance(q.X * r, q.Y * r, q.Z * r, p.X, p.Y, p.Z) < 30_000);
        }).ToArray();
        var (_, clusters) = PlanetRockComputeService.ComputeMineral(placement, cells, dolivine, new PlanetGameVersion("test", "test"), CancellationToken.None);

        PlanetMapCluster Near(double x, double y, double z) => clusters.MinBy(c => PlanetMath.Distance(c.X, c.Y, c.Z, x, y, z))!;
        double Gap(PlanetMapCluster c, double x, double y, double z) => PlanetMath.Distance(c.X, c.Y, c.Z, x, y, z);

        var seen = Near(-694892.4, -694944.0, -197908.9); // position du joueur, à 12 m du sol : 36 cristaux comptés
        Assert.InRange(Gap(seen, -694892.4, -694944.0, -197908.9), 0, 25);
        Assert.Equal(36, seen.RocksWithRule);
        var first = Near(-194639.6, -548831.0, 813142.5); // position du joueur : 13 cristaux comptés
        Assert.InRange(Gap(first, -194639.6, -548831.0, 813142.5), 0, 25);
        Assert.Equal(15, first.RocksWithRule);
        Assert.True(Gap(Near(-654880.6, -721858.1, -232583.2), -654880.6, -721858.1, -232583.2) > 1000);
    }

    /// <summary>Rochers mesurés en jeu : le calcul redonne leurs SCU (à l'unité près pour celui relevé sans décimale).</summary>
    [Theory]
    [InlineData("savrilium", 840507.7, -70150.6, 537970.1, 90, "rock_02_bld_a_0590", 1.44, .02)]
    [InlineData("savrilium", 840507.7, -70150.6, 537970.1, 90, "rock_02_bld_a_0590", 1.26, .02)]
    [InlineData("savrilium", 842830.8, -75386.2, 534220.1, 60, "rock_02_bld_a_1050", 7.46, .05)]
    [InlineData("savrilium", 842830.8, -75386.2, 534220.1, 60, "rock_02_bld_a_0590", 2.15, .02)]
    [InlineData("savrilium", -303625.3, -240135.4, -923679.4, 2, "rock_02_bld_a_1530", 24.10, .15)]
    [InlineData("savrilium", -971539.5, 244778.0, 66081.2, 60, "rock_02_bld_a_1530", 21, .5)]
    [InlineData("savrilium", 483975.5, 461720.7, 748992.7, 60, "rock_02_bld_a_1290", 23.92, .15)]
    [InlineData("titanium", -651333.3, -759392.8, 53746.2, 150, "rock_02_bld_a_0590", 1.65, .02)]
    public void Scu_des_rochers_mesures_en_jeu(string mineral, double x, double y, double z, double radius, string model, double scu, double tolerance)
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var (face, cx, cy) = fx.Terrain.Grid.CellAt(UnitVector.FromPosition(x, y, z));
        var n = (int)(radius / 6) + 3;
        var found = new List<double>();
        foreach (var draw in PlanetMineral.FromDraws(fx.Draws, fx.Catalog).Single(m => m.Key == mineral).Draws)
        {
            var cells = fx.Winners.Cells.Where(c => c.Distribution == draw.Index && c.Face == face && Math.Abs(c.Cx - cx) <= n && Math.Abs(c.Cy - cy) <= n);
            foreach (var r in placement.Place(draw, cells).Where(r => r.WithRule))
            {
                var p = fx.Terrain.CubeToSphere(r.Face, r.U, r.V);
                var h = fx.Terrain.Radius + r.Altitude;
                var asset = placement.Model(r.Model).Asset;
                if (asset.Name == model && PlanetMath.Distance(p.X * h, p.Y * h, p.Z * h, x, y, z) <= radius)
                {
                    found.Add(PlanetRockScu.Of(asset.Name, asset.Size, PlanetRockScale.Of(asset, r.Seed, r.Aggregate)));
                }
            }
        }
        Assert.Contains(found, v => Math.Abs(v - scu) <= tolerance);
    }

    /// <summary>Les rochers recalculés de près sont ceux des amas enregistrés, même pour l'or, qui a deux distributions.</summary>
    [Fact]
    public void Rochers_de_pres_identiques_aux_amas()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);
        var draws = fx.Draws;
        var res = fx.Winners;
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var version = new PlanetGameVersion("test", "test");
        var minerals = PlanetMineral.FromDraws(draws, fx.Catalog);
        Assert.Equal(2, minerals.Single(m => m.Key == "gold").Draws.Count);
        var clusters = new List<PlanetMapCluster>();
        foreach (var key in new[] { "savrilium", "gold", "glacosite" })
        {
            var mineral = minerals.Single(m => m.Key == key);
            // cellules réparties sur toute la planète : les premières sont dans une même région, parfois sans rocher
            var cells = mineral.Draws.SelectMany(d =>
            {
                var all = res.Cells.Where(c => c.Distribution == d.Index).ToArray();
                return all.Where((_, i) => i % Math.Max(1, all.Length / 3000) == 0);
            }).ToList();
            var found = PlanetRockComputeService.ComputeMineral(placement, cells, mineral, version, CancellationToken.None).Clusters;
            Assert.True(found.Count > 0, $"{key} : aucun amas dans l'échantillon de {cells.Count} cellules");
            clusters.AddRange(found);
        }

        var details = new PlanetRockDetails(fx.Terrain, fx.Catalog);
        var rocks = details.Compute(clusters);
        var cellSize = fx.Terrain.Grid.CellSize;
        Assert.Equal(clusters.Count, rocks.Count);
        foreach (var c in clusters)
        {
            var list = rocks[PlanetMapCellKey.Of(c)];
            Assert.Equal(c.Rocks, list.Count(r => r.WithoutRule));
            Assert.Equal(c.RocksWithRule, list.Count(r => r.WithRule));
            var n = Math.Sqrt(c.X * c.X + c.Y * c.Y + c.Z * c.Z);
            Assert.All(list, r => Assert.InRange(PlanetMath.Distance(r.Point.X * n, r.Point.Y * n, r.Point.Z * n, c.X, c.Y, c.Z), 0, cellSize * 1.5));
        }

        // amas d'une autre version du jeu : pas de rochers, la carte garde le rond
        var other = clusters[0] with { DrawRatio = clusters[0].DrawRatio / 2 };
        Assert.Empty(details.Compute([other])[PlanetMapCellKey.Of(other)]);
    }
}
