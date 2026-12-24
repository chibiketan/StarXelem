using Avalonia;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Components;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

/// <summary>Projection de la carte, découpage en tuiles et base <c>planets.db</c>. Sans p4k.</summary>
public class PlanetMapTests
{
    private const double Radius = 1_000_000;

    /// <summary>Distance au sol entre deux points de la sphère unité, en mètres.</summary>
    private static double Arc(UnitVector a, UnitVector b) => Radius * Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1, 1));

    [Theory]
    [InlineData(1000, 0, 0)] // vue lointaine
    [InlineData(1000, 40, 120)]
    [InlineData(5, 0, 0)] // vue locale (5 km de large)
    [InlineData(5, -62.5, -170)]
    [InlineData(0.4, 89.5, 30)]
    public void Projection_et_inverse(double widthKm, double lat, double lon)
    {
        var view = new PlanetMapView(Radius);
        view.Resize(1000, 600);
        view.CenterOn(lat, lon, widthKm * 1000);
        Assert.Equal(widthKm * 1000 <= PlanetMapView.AzimuthalMaxWidth, view.IsAzimuthal);

        foreach (var (sx, sy) in new[] { (500.0, 300.0), (120.0, 80.0), (930.0, 570.0) })
        {
            var p = view.Unproject(sx, sy);
            Assert.NotNull(p);
            Assert.True(view.Project(p.Value, out var x, out var y));
            Assert.Equal(sx, x, 1e-6);
            Assert.Equal(sy, y, 1e-6);
        }
    }

    [Theory]
    [InlineData(500, 300, 500, 300)] // joueur sur la cible
    [InlineData(500, 280, 500, 300)]
    [InlineData(500, 300, 540, 300)] // la cible serait sous l'étiquette
    [InlineData(560, 310, 500, 300)]
    [InlineData(500, 340, 520, 300)]
    [InlineData(200, 300, 800, 300)] // loin : au milieu du trait
    [InlineData(500, 100, 500, 500)]
    public void Etiquette_de_distance_a_cote_des_cercles(double px, double py, double tx, double ty)
    {
        const double width = 70, height = 16, radius = 11;
        var at = PlanetMapControl.TargetLabelPosition(new Point(px, py), new Point(tx, ty), width, height);
        var label = new Rect(at.X - 4, at.Y - height / 2 - 2, width + 8, height + 4);
        foreach (var c in new[] { new Point(px, py), new Point(tx, ty) })
        {
            Assert.False(label.Intersects(new Rect(c.X - radius, c.Y - radius, 2 * radius, 2 * radius)), $"étiquette {label} sur le cercle {c}");
        }
        if (Math.Abs(px - tx) + Math.Abs(py - ty) > 300)
        {
            Assert.Equal(new Point((px + tx) / 2 + 8, (py + ty) / 2), at);
        }
    }

    [Fact]
    public void Vue_locale_distances_justes_depuis_le_centre()
    {
        var view = new PlanetMapView(Radius);
        view.Resize(1000, 600);
        view.CenterOn(30, 10, 10_000); // 10 m par pixel
        var center = view.Unproject(500, 300)!.Value;
        var east = view.Unproject(900, 300)!.Value;
        Assert.Equal(4000, Arc(center, east), 1e-3);
        // le nord est en haut : la latitude croît vers le haut de l'écran
        var north = view.Unproject(500, 100)!.Value;
        Assert.True(PlanetMapView.ToLatLon(north.X, north.Y, north.Z).Latitude > 30);
    }

    [Fact]
    public void Zoom_garde_le_point_vise()
    {
        var view = new PlanetMapView(Radius);
        view.Resize(1000, 600);
        view.CenterOn(12, 34, 50_000);
        var before = view.Unproject(800, 150)!.Value;
        view.Zoom(0.25, 800, 150);
        var after = view.Unproject(800, 150)!.Value;
        Assert.True(Arc(before, after) < 1, $"Écart {Arc(before, after)} m");
    }

    [Fact]
    public void Planete_entiere_tient_dans_la_largeur()
    {
        var view = new PlanetMapView(Radius);
        view.Resize(1000, 600);
        view.ShowWholePlanet();
        Assert.False(view.IsAzimuthal);
        Assert.True(view.ProjectLatLon(0, -179.999, out var left, out _));
        Assert.True(view.ProjectLatLon(0, 179.999, out var right, out _));
        Assert.Equal(1000, right - left, 0.1);
    }

    [Theory]
    [InlineData(0, 0.3, -0.7)]
    [InlineData(1, 0.1, 0.2)]
    [InlineData(2, -0.9, 0.99)]
    [InlineData(3, 0.5, 0.5)]
    [InlineData(4, -0.2, -0.3)]
    [InlineData(5, 0.8, -0.1)]
    public void Faces_du_cube_aller_retour(int face, double u, double v)
    {
        // même convention que PlanetTerrain.CubeToSphere : a = face / 2, s = ±R
        var s = face % 2 == 0 ? Radius : -Radius;
        var a = face / 2;
        double x = a == 0 ? s : u * Radius, y = a == 0 ? u * Radius : a == 1 ? s : v * Radius, z = a == 2 ? s : v * Radius;
        var n = Math.Sqrt(x * x + y * y + z * z);
        var (f, uu, vv) = PlanetMapTiles.FromVector(new UnitVector(x / n, y / n, z / n), Radius);
        Assert.Equal(face, f);
        Assert.Equal(u * Radius, uu, 1e-6);
        Assert.Equal(v * Radius, vv, 1e-6);

        var key = PlanetMapTiles.KeyAt(f, uu, vv, 3, Radius);
        Assert.InRange(key.I, 0, 7);
        Assert.Equal(key.I >> 1, key.Parent.I);
    }

    [Fact]
    public void Niveau_des_tuiles_selon_l_echelle()
    {
        // une tuile de 256 px couvre entre 256 et 512 px à l'écran
        foreach (var mpp in new[] { 2000.0, 100, 10, 1, 0.2 })
        {
            var level = PlanetMapTiles.LevelFor(mpp, Radius);
            var screen = 2 * Radius / (1 << level) / mpp;
            if (level is > 0 and < PlanetMapTiles.MaxLevel)
            {
                Assert.InRange(screen, 256 - 1e-6, 512 + 1e-6);
            }
        }
    }

    [Fact]
    public async Task Base_enregistre_et_relit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"starxelem-planets-{Guid.NewGuid():N}.db");
        try
        {
            var store = new PlanetMapStore(NullLogger<PlanetMapStore>.Instance, path);
            var version = new PlanetGameVersion("LIVE:13468618", "LIVE 5.0.205.33738");
            var frame = new PlanetFrame(1, 2, 3, 0, 0, 1, 2.48, 94.1652, PlanetFrame.Nyx1RefUtc);
            await store.SaveContextAsync(new PlanetMapContext(version, 1_000_123.5, frame,
                [new PlanetMapPlace("Rayari Anvik", "Hub", true, 1, 2, 3), new PlanetMapPlace("Grotte", "General", false, 4, 5, 6)],
                [new PlanetMapRockModel(36, "rock_a", 9.3, 0.8, 1.2)], [new PlanetMapMineralInfo("savrilium", 1600)]));
            var cluster = new PlanetMapCluster("savrilium", 2, 10, 20, 0.1, 0.2, 0.97, 75.9, 63.4, 412.5, 5, 3, 12.5, 0.42,
                PlanetRockConfidence.Medium, [36, 37], [36]);
            await store.SaveMineralAsync(new PlanetMineralRecord("savrilium", version, PlanetMineralStatus.Done, DateTime.UtcNow, 1, 1, 5, null), [cluster]);
            await store.MarkMineralAsync(new PlanetMineralRecord("torite", version, PlanetMineralStatus.Failed, DateTime.UtcNow, 0, 0, 0, "erreur"));

            // nouvelle instance : relecture depuis le fichier
            var again = new PlanetMapStore(NullLogger<PlanetMapStore>.Instance, path);
            var summary = await again.GetSummaryAsync();
            Assert.Equal(version, summary.ContextVersion);
            Assert.Equal(1_000_123.5, summary.Radius);
            Assert.Equal(frame, summary.Frame);
            Assert.Equal(2, summary.Places.Count);
            Assert.Single(summary.Places, p => p.IsHub);
            Assert.Equal(9.3, Assert.Single(summary.Models).Size);
            Assert.Equal(PlanetMineralStatus.Done, summary.Minerals.Single(m => m.Key == "savrilium").Status);
            Assert.Equal("erreur", summary.Minerals.Single(m => m.Key == "torite").Error);

            // un échec reste à calculer, et un calcul ne vaut que pour sa version du jeu
            Assert.Equal(["savrilium"], summary.FinishedMinerals(version));
            Assert.Empty(summary.FinishedMinerals(new PlanetGameVersion("LIVE:1", "LIVE 5.0.205.33738")));
            Assert.Empty(summary.FinishedMinerals(null));

            var read = Assert.Single(await again.GetClustersAsync("savrilium"));
            Assert.Equal(cluster with { Models = read.Models, ModelsWithRule = read.ModelsWithRule }, read);
            Assert.Equal([36, 37], read.Models);
            Assert.Equal([36], read.ModelsWithRule);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}

/// <summary>Cap, distance, SCU et filtres de l'écran carte. Sans p4k.</summary>
public class PlanetMapGeoTests
{
    [Theory]
    [InlineData(0, 0, 0.001, 0, 0)] // vers le nord
    [InlineData(0, 0, 0, 0.001, 90)] // vers l'est
    [InlineData(0, 0, -0.001, 0, 180)]
    [InlineData(0, 0, 0, -0.001, 270)]
    [InlineData(45, 30, 0.001, 0.001, 45)]
    public void Cap_comme_la_boussole(double lat, double lon, double dLat, double dLon, double expected)
    {
        var a = PlanetMapView.ToVector(lat, lon);
        var b = PlanetMapView.ToVector(lat + dLat, lon + dLon / Math.Cos(lat * Math.PI / 180));
        const double r = 1_000_000;
        var cap = PlanetMapGeo.Heading(a.X * r, a.Y * r, a.Z * r, b.X * r, b.Y * r, b.Z * r);
        var diff = Math.Abs((cap - expected + 540) % 360 - 180);
        Assert.True(diff < 0.1, $"cap {cap:F3}° pour {expected}°");
    }

    [Fact]
    public void Scu_cale_sur_le_rocher_mesure()
    {
        Assert.Equal(7.46, PlanetRockScu.AtScaleOne(9.34), 1e-9);
        var (min, max) = PlanetRockScu.Range(9.34);
        Assert.Equal(7.46 * 0.57, min, 1e-9);
        Assert.Equal(7.46 * 1.73, max, 1e-9);
        Assert.Equal(7.46 / 8, PlanetRockScu.AtScaleOne(9.34 / 2), 1e-9);
    }

    [Fact]
    public void Signature_des_rochers_V5_d_abord()
    {
        static Services.Mining.MineableRockSignature Rock(string name, string key, int sig) =>
            new(name, new Services.Mining.MineralBaseSignature(key, key, "", sig, Services.Mining.MiningKind.ShipOrSurface));
        var infos = PlanetRockSignatures.Pick(
            [Rock("EntityClassDefinition.MineableRock_SurfaceRare_Savrilium", "savrilium", 3200),
             Rock("EntityClassDefinition.MineableRock_SurfaceRare_Savrilium_v5", "savrilium", 1600),
             Rock("EntityClassDefinition.MineableRock_Fps_Aphorite", "aphorite", 3000)],
            ["savrilium", "aphorite", "inconnu"]);
        Assert.Equal([new PlanetMapMineralInfo("savrilium", 1600), new PlanetMapMineralInfo("aphorite", 3000)], infos);
    }

    /// <summary>Scan : un minéral garde sa signature ordinaire et celle de Nyx I, sauf si elles sont égales.</summary>
    [Fact]
    public void Signatures_du_scan_ordinaire_et_nyx1()
    {
        static MineableRockSignature Rock(string name, string key, int sig, MiningKind kind = MiningKind.ShipOrSurface) =>
            new($"EntityClassDefinition.MineableRock_{name}", new MineralBaseSignature(key, key, "", sig, kind));
        var bases = MineralSignatureSelection.Select(
            [Rock("SurfaceRare_Gold_v5", "gold", 1782), Rock("AsteroidRare_Gold", "gold", 3585), Rock("SurfaceRare_Gold", "gold", 3585),
             Rock("SurfaceUncommon_Torite", "torite", 3900), Rock("SurfaceUncommon_Torite_v5", "torite", 1950),
             Rock("FPS_Aphorite_v5", "aphorite", 3000, MiningKind.Fps), Rock("FPS_Aphorite", "aphorite", 3000, MiningKind.Fps)]);
        Assert.Equal([("gold", 3585, ""), ("gold", 1782, "Nyx I"), ("torite", 3900, ""), ("torite", 1950, "Nyx I"), ("aphorite", 3000, "")],
            bases.Select(b => (b.MineralKey, b.BaseSignature, b.Planet)));

        var rows = MineralSignatureGenerator.Generate(bases).ToList();
        Assert.Equal(rows.Count, rows.Select(r => (r.MineralKey, r.MiningType, r.Planet, r.ClusterSize)).Distinct().Count());
        // 3 900 : une torite ailleurs, ou deux sur Nyx I
        Assert.Equal(["1× torite", "2× torite · Nyx I"], rows.Where(r => r.Signature == 3900).OrderBy(r => r.ClusterSize)
            .Select(r => $"{r.ClusterSize}× {StarXelem.Services.Scan.OverlayNotificationService.MineralLabel(r)}"));
    }

    [Fact]
    public async Task Comptes_de_la_base_conformes_au_filtre()
    {
        var path = Path.Combine(Path.GetTempPath(), $"starxelem-planets-{Guid.NewGuid():N}.db");
        try
        {
            var store = new PlanetMapStore(NullLogger<PlanetMapStore>.Instance, path);
            var version = new PlanetGameVersion("v", "v");
            var rnd = new Random(7);
            var clusters = new List<PlanetMapCluster>();
            for (var i = 0; i < 400; i++)
            {
                var n = rnd.Next(0, 4);
                var nr = rnd.Next(0, 4);
                if (n + nr == 0)
                {
                    n = 1;
                }
                var models = Enumerable.Range(0, n).Select(_ => rnd.Next(30, 34)).ToArray();
                var modelsr = Enumerable.Range(0, nr).Select(_ => rnd.Next(30, 34)).ToArray();
                clusters.Add(new PlanetMapCluster("torite", 0, i, 0, 0, 0, 0, 0, 0, 0, n, nr, rnd.NextDouble() * 50, 0.5,
                    (PlanetRockConfidence)rnd.Next(0, 3), models, modelsr));
            }
            await store.SaveMineralAsync(new PlanetMineralRecord("torite", version, PlanetMineralStatus.Done, DateTime.UtcNow, 0, 0, 0, null), clusters);

            var filters = new[]
            {
                PlanetClusterFilter.Default,
                PlanetClusterFilter.Default with { ApplyRule = false },
                PlanetClusterFilter.Default with { Confidences = new HashSet<PlanetRockConfidence> { PlanetRockConfidence.Strong, PlanetRockConfidence.Weak } },
                PlanetClusterFilter.Default with { ModelIndices = new HashSet<int> { 31, 33 }, MinRocks = 2 },
                PlanetClusterFilter.Default with { ApplyRule = false, MaxRocks = 2, MinSlope = 10, MaxSlope = 30 },
                PlanetClusterFilter.Default with { Certainties = new HashSet<PlanetRuleCertainty> { PlanetRuleCertainty.Uncertain } },
                PlanetClusterFilter.Default with { ApplyRule = false, Certainties = new HashSet<PlanetRuleCertainty> { PlanetRuleCertainty.Sure } },
            };
            foreach (var filter in filters)
            {
                var counts = await store.CountClustersAsync(filter);
                Assert.Equal(clusters.Count(filter.Matches), counts.GetValueOrDefault("torite"));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}

/// <summary>Liste des minerais calculés par l'écran carte. Ignoré sans p4k.</summary>
public class PlanetMineralTests(Nyx1Fixture fx) : IClassFixture<Nyx1Fixture>
{
    [Fact]
    public void Dix_neuf_minerais_regroupes_par_ressource()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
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
        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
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
        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var res = Winners(draws);
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var savrilium = PlanetMineral.FromDraws(draws, fx.Catalog).Single(m => m.Key == "savrilium");
        var version = new PlanetGameVersion("test", "test");

        var (record, clusters) = PlanetRockComputeService.ComputeMineral(placement, res.Cells, savrilium, version, CancellationToken.None);
        Assert.Equal(PlanetMineralStatus.Done, record.Status);
        Assert.Equal(40_172, record.Rocks);
        Assert.Equal(25_226, record.Clusters);
        Assert.Equal(40_172, clusters.Sum(c => c.Rocks));
        Assert.Equal(18_648, clusters.Sum(c => c.RocksWithRule));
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

        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var res = Winners(draws);
        var placement = new PlanetRockPlacement(fx.Terrain, fx.Catalog);
        var dolivine = PlanetMineral.FromDraws(draws, fx.Catalog).Single(m => m.Key == "dolivine");
        // seulement autour des trois points : la planète entière demande 50 s
        (double X, double Y, double Z)[] points = [(-694892.4, -694944.0, -197908.9), (-194639.6, -548831.0, 813142.5), (-654880.6, -721858.1, -232583.2)];
        var cellSize = 2 * fx.Terrain.Radius / PlanetCellDraw.CellsPerSide;
        var cells = res.Cells.Where(placement.CellFilter(dolivine.Draws)).Where(c =>
        {
            var q = fx.Terrain.CubeToSphere(c.Face, (c.Cx + .5) * cellSize, (c.Cy + .5) * cellSize);
            var r = fx.Terrain.Radius;
            return points.Any(p => PlanetMapGeo.Distance(q.X * r, q.Y * r, q.Z * r, p.X, p.Y, p.Z) < 30_000);
        }).ToArray();
        var (_, clusters) = PlanetRockComputeService.ComputeMineral(placement, cells, dolivine, new PlanetGameVersion("test", "test"), CancellationToken.None);

        PlanetMapCluster Near(double x, double y, double z) => clusters.MinBy(c => PlanetMapGeo.Distance(c.X, c.Y, c.Z, x, y, z))!;
        double Gap(PlanetMapCluster c, double x, double y, double z) => PlanetMapGeo.Distance(c.X, c.Y, c.Z, x, y, z);

        var seen = Near(-694892.4, -694944.0, -197908.9); // position du joueur, à 12 m du sol : 36 cristaux comptés
        Assert.InRange(Gap(seen, -694892.4, -694944.0, -197908.9), 0, 25);
        Assert.Equal(34, seen.RocksWithRule);
        var first = Near(-194639.6, -548831.0, 813142.5); // position du joueur : 13 cristaux comptés
        Assert.InRange(Gap(first, -194639.6, -548831.0, 813142.5), 0, 25);
        Assert.Equal(15, first.RocksWithRule);
        Assert.True(Gap(Near(-654880.6, -721858.1, -232583.2), -654880.6, -721858.1, -232583.2) > 1000);
    }

    private static PlanetCellWinnersResult? _winners;

    /// <summary>Cellules gagnantes, avec les étiquettes de biome comme le service de calcul (sans elles, la glacosite n'a aucune cellule) ; une fois pour la classe.</summary>
    private PlanetCellWinnersResult Winners(IReadOnlyList<PlanetDistributionDraw> draws) =>
        _winners ??= PlanetCellWinners.Compute(fx.Terrain, draws, fx.Catalog.ResourceZones(fx.Ale), tags: new PlanetBiomeTags(fx.Terrain, fx.Catalog));

    /// <summary>Les rochers recalculés de près sont ceux des amas enregistrés, même pour l'or, qui a deux distributions.</summary>
    [Fact]
    public void Rochers_de_pres_identiques_aux_amas()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);
        var draws = PlanetDistributionThresholds.Compute(fx.Data, fx.Catalog);
        var res = Winners(draws);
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
        var cellSize = 2 * fx.Terrain.Radius / PlanetCellDraw.CellsPerSide;
        Assert.Equal(clusters.Count, rocks.Count);
        foreach (var c in clusters)
        {
            var list = rocks[PlanetMapCellKey.Of(c)];
            Assert.Equal(c.Rocks, list.Count(r => r.WithoutRule));
            Assert.Equal(c.RocksWithRule, list.Count(r => r.WithRule));
            var n = Math.Sqrt(c.X * c.X + c.Y * c.Y + c.Z * c.Z);
            Assert.All(list, r => Assert.InRange(PlanetMapGeo.Distance(r.Point.X * n, r.Point.Y * n, r.Point.Z * n, c.X, c.Y, c.Z), 0, cellSize * 1.5));
        }

        // amas d'une autre version du jeu : pas de rochers, la carte garde le rond
        var other = clusters[0] with { DrawRatio = clusters[0].DrawRatio / 2 };
        Assert.Empty(details.Compute([other])[PlanetMapCellKey.Of(other)]);
    }
}

public class PlanetMapDetailTests
{
    [Theory]
    [InlineData(1000.0 / 1450, 100)]
    [InlineData(0.5, 50)]
    [InlineData(0.2, 20)]
    [InlineData(0.05, 5)]
    public void Carreaux_du_quadrillage_en_nombres_ronds(double metersPerPixel, double expected) =>
        Assert.Equal(expected, StarXelem.Components.PlanetMapControl.GridStep(metersPerPixel), 6);

    [Fact]
    public void Minerais_de_Nyx_I_tires_des_rochers_v5()
    {
        var globals = new MiningGlobals("test", 1, 1, 1, 1, 1, 1, 1);
        MiningRock Rock(string name, string resource) => new(name, name, name, "Other", "", "", false, "", 0,
            [new MiningCompositionPart(0, new MiningElement(name, name, resource, resource, 1, 1, 1), 0, 1, 1, 1)], globals);
        var catalog = MiningCatalog.Empty with
        {
            Rocks =
            [
                Rock("MineableRock_SurfaceLegendary_Savrilium_v5", "ref-savrilium"), Rock("MineableRock_FPS_Aphorite_v5", "ref-aphorite"),
                Rock("MineableRock_SurfaceRare_Riccite", "ref-riccite"),
            ],
        };
        var map = MiningCatalogFilter.Nyx1Minerals(catalog);
        Assert.Equal(2, map.Count);
        Assert.Equal("savrilium", map["REF-savrilium"]);
        Assert.Equal("aphorite", map["ref-aphorite"]);
    }
}
