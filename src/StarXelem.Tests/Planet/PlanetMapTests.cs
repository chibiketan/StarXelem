using Avalonia;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Components.PlanetMap;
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
        var at = PlanetMapOverlayLayer.TargetLabelPosition(new Point(px, py), new Point(tx, ty), width, height);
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
        var (f, uu, vv) = new UnitVector(x / n, y / n, z / n).ToCube(Radius);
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
                PlanetRockConfidence.Medium, [36, 37], [36], 12.5, 7.46);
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
