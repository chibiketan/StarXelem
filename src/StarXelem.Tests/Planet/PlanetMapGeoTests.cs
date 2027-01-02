using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Tests.Planet;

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

    /// <summary>Le curseur va de 1 à « 25 et plus » : aux deux bouts il ne filtre pas, et il laisse toujours passer les gemmes.</summary>
    [Fact]
    public void Curseur_en_scu()
    {
        var filters = new ViewModels.PlanetMapFiltersViewModel();
        Assert.Null(filters.Build().MinScu);
        Assert.Null(filters.Build().MaxScu);
        Assert.False(filters.HasFilters);

        filters.SetGemMinerals(["glacosite"]);
        filters.ScuMinStep = 4;
        filters.ScuMaxStep = 7;
        var filter = filters.Build();
        Assert.Equal((5, 10), (filter.MinScu, filter.MaxScu));
        Assert.Equal("5 à 10 SCU", filters.ScuRangeText);
        Assert.Equal(1, filters.FilterCount);

        PlanetMapCluster Cluster(string mineral, double scu) => new(mineral, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, PlanetRockConfidence.Strong, [0], [0], scu, scu);
        Assert.True(filter.Matches(Cluster("savrilium", 7.5)));
        Assert.False(filter.Matches(Cluster("savrilium", 1.4)));
        Assert.False(filter.Matches(Cluster("savrilium", 24)));
        Assert.True(filter.Matches(Cluster("glacosite", .1)));
    }

    [Fact]
    public void Scu_d_un_rocher()
    {
        // modèle mesuré en jeu, puis modèle inconnu estimé d'après sa taille
        Assert.Equal(22.56 * 8, PlanetRockScu.Of("rock_02_bld_a_1530", 15.9, 2), 1e-9);
        Assert.Equal(6.98 / 8, PlanetRockScu.Of("inconnu", 9.34 / 2, 1), 1e-9);
        Assert.True(PlanetRockScu.IsMeasured("rock_02_bld_a_0590"));
        Assert.False(PlanetRockScu.IsMeasured("rock_02_bld_a_0730"));
    }

    [Theory]
    [InlineData(.1, .25)]
    [InlineData(.25, .25)]
    [InlineData(4, 4)]
    [InlineData(9, 4)]
    public void Echelle_bornee_aux_paliers_du_jeu(double scale, double expected) => Assert.Equal(expected, PlanetRockScale.Round(scale), 1e-9);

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
                    (PlanetRockConfidence)rnd.Next(0, 3), models, modelsr, rnd.NextDouble() * 30, nr > 0 ? rnd.NextDouble() * 30 : 0));
            }
            await store.SaveMineralAsync(new PlanetMineralRecord("torite", version, PlanetMineralStatus.Done, DateTime.UtcNow, 0, 0, 0, null), clusters);

            var filters = new[]
            {
                PlanetClusterFilter.Default,
                PlanetClusterFilter.Default with { ApplyRule = false },
                PlanetClusterFilter.Default with { Confidences = new HashSet<PlanetRockConfidence> { PlanetRockConfidence.Strong, PlanetRockConfidence.Weak } },
                PlanetClusterFilter.Default with { MinScu = 5, MinRocks = 2 },
                PlanetClusterFilter.Default with { ApplyRule = false, MinScu = 2, MaxScu = 20 },
                PlanetClusterFilter.Default with { MaxScu = 3, GemMinerals = new HashSet<string> { "glacosite", "torite" } },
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
