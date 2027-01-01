using System.Text.Json;
using StarXelem.Services.Planet;
using static StarXelem.Tests.Planet.Nyx1Fixture;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Compare la lecture de Nyx I dans le p4k à l'échantillon produit par les scripts Python de la simulation
/// (<c>Planet/Reference</c>, voir <c>ref_terrain.py</c> et <c>ref_terrain_jeu.py</c>). Ignorés sans p4k.
/// </summary>
[Collection(Nyx1Collection.Name)]
public class Nyx1ReferenceTests(Nyx1Fixture fx)
{
    private void RequireP4k() => Assert.SkipUnless(fx.Available, fx.SkipReason);

    [Fact]
    public void Ale_donne_les_parametres_de_la_sphere()
    {
        RequireP4k();

        Assert.Equal(1e6, fx.Ale.TerrainRadius);
        Assert.Equal(12000, fx.Ale.ScaleH);
        Assert.Equal(2.73797011, fx.Ale.FractalScale);
        Assert.Equal(16, fx.Ale.EcoSystemGuids.Count);
        Assert.Equal(4, fx.Ale.GeologySetGuids.Count);
        Assert.Equal(5, fx.Ale.SoilSetGuids.Count);
        Assert.Equal(23, fx.Ale.ResourceDistributions.Count);
        Assert.Equal(4096 * 2048, fx.Ale.EcoIndex.Length);
        Assert.Equal(4096 * 2048, fx.Ale.RandomOffset.Length);
    }

    [Fact]
    public void Lieux_25_hubs_1421_lieux_generaux_348_sans_fiche()
    {
        RequireP4k();

        Assert.Equal(25, fx.Pois.Count(p => p.Preset?.Name == "Hub"));
        Assert.Equal(1421, fx.Pois.Count(p => p.Preset?.Name == "General"));
        Assert.Equal(348, fx.Pois.Count(p => p.Preset is null));
        Assert.Equal(25, fx.Pois.Count(p => p.IsVisibleOnStarmap));
    }

    [Fact]
    public void Lieux_egaux_a_la_reference()
    {
        RequireP4k();
        var rows = ReadCsv("nyx1-ref-lieux.csv");

        Assert.Equal(rows.Count, fx.Pois.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var p = fx.Pois[i];
            Assert.Equal(r["name"], p.EntityName);
            Assert.Equal(r["locationType"], p.LocationType);
            Assert.Equal(Num(r["x"]), p.X, 1e-6);
            Assert.Equal(Num(r["y"]), p.Y, 1e-6);
            Assert.Equal(Num(r["z"]), p.Z, 1e-6);
        }
    }

    [Fact]
    public void Hubs_egaux_a_la_reference()
    {
        RequireP4k();
        var expected = ReadCsv("nyx1-ref-hubs.csv").Select(r => r["name"]).Order(StringComparer.Ordinal);

        Assert.Equal(expected, fx.Pois.Where(p => p.IsVisibleOnStarmap).Select(p => p.EntityName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Cartes_globales_egales_a_la_reference()
    {
        RequireP4k();
        using var doc = JsonDocument.Parse(File.ReadAllText(Nyx1Fixture.ReferencePath("nyx1-ref-stats.json")));
        var s = doc.RootElement;

        static long[] Counts(byte[] v, int n)
        {
            var c = new long[n];
            foreach (var x in v)
            {
                c[x]++;
            }
            return c;
        }

        long[] Expected(string name) => s.GetProperty(name).EnumerateArray().Select(x => x.GetInt64()).ToArray();

        Assert.Equal(s.GetProperty("land_pixels").GetInt64(), fx.Data.Land.LongCount(x => x));
        Assert.Equal(Expected("geo_counts"), Counts(fx.Data.Geology, 4));
        Assert.Equal(Expected("soil_counts"), Counts(fx.Data.Soil, 5));
        Assert.Equal(Expected("eco_counts"), Counts(fx.Ale.EcoIndex, 16));
    }

    [Fact]
    public void Terrain_egal_a_la_reference_au_bit_pres()
    {
        RequireP4k();
        var t = fx.Terrain;
        var d = fx.Data;

        foreach (var r in ReadCsv("nyx1-ref-terrain.csv"))
        {
            var face = int.Parse(r["face"]);
            var u = Num(r["u"]);
            var v = Num(r["v"]);
            var p = t.CubeToSphere(face, u, v);
            var c = t.Context(p);
            var k = c.Iv0 * d.Ale.SplatWidth + c.Iu0;
            var z = PlanetTerrain.ZoneIndex(p);
            var at = $"face {face}, u {r["u"]}, v {r["v"]}";

            Assert.True(Num(r["px"]) == p.X && Num(r["py"]) == p.Y && Num(r["pz"]) == p.Z, $"position, {at}");
            Assert.True(Num(r["eco"]) == d.Ale.EcoIndex[k] && Num(r["ro"]) == d.Ale.RandomOffset[k], $"écosystème, {at}");
            Assert.True(Num(r["agregat"]) == t.Aggregate(c), $"affleurement, {at}");
            Assert.True(Num(r["melange_b"]) == t.LocalSoilRaw(c), $"sol local, {at}");
            Assert.True(Num(r["solglobal"]) == t.GlobalSoil(c), $"sol global, {at}");
            Assert.True(Num(r["sol"]) == t.SoilDepth(c), $"épaisseur du sol, {at}");
            Assert.True(Num(r["altloc"]) == t.LocalAltitude(c), $"altitude locale, {at}");
            Assert.True(Num(r["altglobal"]) == t.GlobalAltitude(c), $"altitude globale, {at}");
            Assert.True(Num(r["pente"]) == t.Slope(face, u, v), $"pente, {at}");
            Assert.True(Num(r["couche"]) == t.MediumLayer(face, u, v, p), $"couche intermédiaire, {at}");
            Assert.True(Num(r["geo"]) == d.Geology[z] && Num(r["soil"]) == d.Soil[z] && Num(r["ss"]) == d.SoilSubZone[z], $"zones, {at}");
            Assert.True((Num(r["land"]) == 1) == d.Land[PlanetTerrain.LandIndex(p)], $"terres, {at}");
        }
    }

    /// <summary>Constantes de savrilium.py : taille et affleurement minimal des modèles de rochers, probabilités de taille par géologie.</summary>
    private static readonly double[] RefSizes = [1.07569, 1.32275, 1.69105, 2.67218, 3.64966, 4.56265, 5.63184, 7.21544, 9.59724, 9.3436, 12.9445, 15.9058];

    private static readonly double[] RefAggMin = [.3, .325, .35, .375, .4, .43, .46, .5, .525, .55, .575, .6];

    private static readonly double[][] RefSizeProb =
    [
        [1, .846, .281, .194, .119, .256, .644, 1], [1, .846, .281, .194, .119, .239, .655, 1], [1, .846, .281, .194, .119, .209, .66, .989],
        [1, .798, .281, .181, .066, .309, .729, 1],
    ];

    /// <summary>Sol mesuré comme le jeu le fait pour placer un rocher : coordonnées en double, relief et inclinaison (référence écrite par le Python).</summary>
    [Fact]
    public void Sol_aux_points_egal_a_la_reference()
    {
        RequireP4k();
        var t = fx.Terrain;

        foreach (var r in ReadCsv("nyx1-ref-points.csv"))
        {
            var face = int.Parse(r["face"]);
            var u = Num(r["u"]);
            var v = Num(r["v"]);
            var c = t.PointContext(t.CubeToSphere(face, u, v));
            var ground = t.GroundPoint(face, u, v);
            var at = $"face {face}, u {r["u"]}, v {r["v"]}";

            Assert.True(Math.Abs(Num(r["agregat"]) - t.Aggregate(c)) < 1e-12, $"affleurement, {at}");
            Assert.True(Math.Abs(Num(r["sol"]) - t.SoilDepth(c)) < 1e-12, $"épaisseur du sol, {at}");
            Assert.True(Math.Abs(Num(r["altitude"]) - ground.Altitude) < 1e-8, $"altitude, {at}");
            Assert.True(Math.Abs(Num(r["montee_x"]) - ground.RiseX) < 1e-8 && Math.Abs(Num(r["montee_y"]) - ground.RiseY) < 1e-8, $"inclinaison, {at}");
        }
    }

    [Fact]
    public void Geologies_et_modeles_egaux_aux_constantes_de_la_simulation()
    {
        RequireP4k();

        for (var g = 0; g < fx.Ale.GeologySetGuids.Count; g++)
        {
            var geo = fx.Catalog.Geologies[fx.Ale.GeologySetGuids[g]];
            Assert.Equal(RefSizeProb[g], geo.SizeProbabilities);
            var rocks = geo.ScatteredAssets.Select(a => fx.Catalog.Assets[a]).Where(a => a.MineableCfgPath.Length > 0).ToList();
            Assert.NotEmpty(rocks);
            foreach (var r in rocks)
            {
                var i = Array.IndexOf(RefSizes, r.Size);
                Assert.True(i >= 0, $"taille inconnue : {r.Name} {r.Size}");
                Assert.Equal(RefAggMin[i], r.AggregateSize);
                Assert.Equal(2 - RefAggMin[i], r.AggregateSizeMax, 1e-12);
            }
        }
    }

    [Fact]
    public void Sous_zones_des_ressources_egales_a_la_reference()
    {
        RequireP4k();
        var rows = ReadCsv("nyx1-ref-distributions.csv");
        var zones = fx.Catalog.ResourceZones(fx.Ale);

        Assert.Equal(rows.Count, zones.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var z = zones[i];
            Assert.Equal(r["ressource"], z.ResourceName);
            Assert.Equal(PlanetAle.ParseKind(r["type"]), z.Distribution.Kind);
            Assert.Equal(r["nom"], z.Distribution.Name);
            Assert.Equal(int.Parse(r["id"]), z.ZoneId);
            Assert.Equal(int.Parse(r["debut"]), z.Start);
            Assert.Equal(int.Parse(r["fin"]), z.End);
            Assert.Equal(Num(r["densite"]), z.Distribution.Density);
        }
    }
}
