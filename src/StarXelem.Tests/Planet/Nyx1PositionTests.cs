using System.Buffers.Binary;
using System.Globalization;
using StarXelem.Services.Planet;
using StarXelem.Services.Position;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Position du joueur (étape 5) : repère tournant de Nyx I, lecture de <c>/showlocation</c>, heure SNTP. Données de la note
/// d'implémentation (§ 4 et annexe) ; seul le test du repère lu dans le p4k est ignoré sans p4k.
/// </summary>
public class Nyx1PositionTests(Nyx1Fixture fx) : IClassFixture<Nyx1Fixture>
{
    private const double Cx = 6_469_339_219.7629251, Cy = -3_794_425_469.1674671;

    private static PlanetFrame Frame(double thetaRefDeg, DateTime refUtc) => new(Cx, Cy, 0, 0, 0, 1, 2.48, thetaRefDeg, refUtc);

    private static PlanetFrame Delivered => Frame(PlanetFrame.Nyx1ThetaRefDeg, PlanetFrame.Nyx1RefUtc);

    private static double Dist(double ax, double ay, double az, double bx, double by, double bz) =>
        Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by) + (az - bz) * (az - bz));

    [Fact]
    public void Repere_de_Nyx1_lu_dans_le_p4k()
    {
        Assert.SkipUnless(fx.Available, fx.SkipReason);

        var f = fx.Frame;
        Assert.Equal(Cx, f.CenterX, 1e-3);
        Assert.Equal(Cy, f.CenterY, 1e-3);
        Assert.Equal(0, f.CenterZ, 1e-3);
        Assert.Equal((0d, 0d, 1d), (f.AxisX, f.AxisY, f.AxisZ));
        Assert.Equal(2.48, f.RotationPeriodHours);
        Assert.Equal(PlanetFrame.Nyx1ThetaRefDeg, f.ThetaRefDeg);
    }

    /// <summary>
    /// Les 18 captures <c>r_DisplayInfo</c> (annexe de la note) : avec θ_ref = 94,145° et l'heure non synchronisée du PC (fichier − 0,3 s),
    /// l'écart à la console est celui que donne <c>rotation_nyx1.py</c> au centimètre près, et la distance à l'axe est conservée à 10 m près.
    /// </summary>
    [Fact]
    public void Dix_huit_captures_comme_le_Python()
    {
        var frame = Frame(94.145, PlanetFrame.Nyx1RefUtc);
        var rows = File.ReadLines(Nyx1Fixture.ReferencePath("nyx1-ref-captures.csv")).Skip(1)
            .Select(l => l.Split(';')).ToList();
        Assert.Equal(18, rows.Count);
        foreach (var r in rows)
        {
            var utc = DateTime.Parse(r[1], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            double Km(int i) => double.Parse(r[i], CultureInfo.InvariantCulture) * 1000;
            var z = r[4] == "" ? 0 : Km(4);
            var (x, y, pz) = frame.ToPlanet(Km(5), Km(6), z, utc);
            Assert.Equal(z, pz, 1e-6);
            var gap = Math.Sqrt((x - Km(2)) * (x - Km(2)) + (y - Km(3)) * (y - Km(3)));
            Assert.Equal(double.Parse(r[7], CultureInfo.InvariantCulture), gap, 0.05);
            Assert.InRange(Math.Sqrt(x * x + y * y) - Math.Sqrt(Km(2) * Km(2) + Km(3) * Km(3)), -10, 10);
        }
    }

    /// <summary>Les 3 copies horodatées par SNTP (annexe) retombent à moins de 10 m de la console avec l'angle livré.</summary>
    [Theory]
    [InlineData("2026-12-21T09:34:31.142Z", "Coordinates: x:6469965360.853009 y:-3794994650.047385 z:534258.843897", 842.8137, -75.3954, 534.2597)]
    [InlineData("2026-12-21T09:35:05.792Z", "Coordinates: x:6469979056.728035 y:-3794979218.760357 z:534255.851152", 842.8209, -75.3930, 534.2560)]
    [InlineData("2026-12-21T09:35:49.015Z", "Coordinates: x:6469995605.141856 y:-3794959488.160192 z:534259.476893", 842.8145, -75.3936, 534.2604)]
    public void Copie_horodatee_a_moins_de_10_m(string utc, string copy, double cx, double cy, double cz)
    {
        Assert.True(ShowLocationParser.TryParse(copy, out var x, out var y, out var z));
        var t = DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        var (px, py, pz) = Delivered.ToPlanet(x, y, z, t);
        // la copie est l'origine du personnage, la console sa caméra : jusqu'à ~1 m plus bas
        Assert.InRange(Dist(px, py, pz, cx * 1000, cy * 1000, cz * 1000), 0, 10);
    }

    /// <summary>
    /// Copie du § 4.1 (<c>game-337</c>) : prise 0,73 s après la capture n° 24. Avec l'angle mesuré sur la capture elle-même, elle tombe à
    /// 1,7 m de la console.
    /// </summary>
    [Fact]
    public void Copie_du_paragraphe_4_1_a_1_7_m()
    {
        double rx = 6_469_585_202.7 - Cx, ry = -3_795_235_110.2 - Cy, nx = 842_817.9, ny = -75_393.2;
        var theta = (Math.Atan2(ry, rx) - Math.Atan2(ny, nx)) * 180 / Math.PI;
        var capture = new DateTime(2026, 12, 21, 9, 21, 47, DateTimeKind.Utc);
        var frame = Frame(theta, capture);
        Assert.True(ShowLocationParser.TryParse("Coordinates: x:6469585616.639527 y:-3795234982.699815 z:534253.339446", out var x, out var y, out var z));
        Assert.InRange(Dist(x, y, z, 6_469_585_202.7, -3_795_235_110.2, 534_254.1), 420, 445); // 433 m de rotation entre la capture et la copie
        var (px, py, pz) = frame.ToPlanet(x, y, z, capture.AddSeconds(.73));
        Assert.InRange(Dist(px, py, pz, nx, ny, 534_254.1), 1, 2.5);
    }

    [Fact]
    public void Aller_retour_entre_les_reperes()
    {
        var t = new DateTime(2026, 12, 22, 13, 5, 7, 250, DateTimeKind.Utc);
        var (x, y, z) = Delivered.ToRoot(842_817.9, -75_393.2, 534_254.1, t);
        var (px, py, pz) = Delivered.ToPlanet(x, y, z, t);
        Assert.InRange(Dist(px, py, pz, 842_817.9, -75_393.2, 534_254.1), 0, 1e-4);
        // un tour en 2,48 h
        var (qx, qy, _) = Delivered.ToPlanet(x, y, z, t.AddHours(2.48));
        Assert.InRange(Dist(qx, qy, 0, px, py, 0), 0, 1e-3);
    }

    [Theory]
    [InlineData("Coordinates: x:6469585616.639527 y:-3795234982.699815 z:534253.339446", true)]
    [InlineData("  Coordinates: x:-1.5 y:2 z:-3.25\r\n", true)]
    [InlineData("Coordinates: x:1,5 y:2 z:3", false)]
    [InlineData("Zone: nyx1 Pos: 842.8179km -75.3932km 534.2541km", false)]
    [InlineData("", false)]
    public void Lecture_du_texte_copie(string text, bool ok)
    {
        Assert.Equal(ok, ShowLocationParser.TryParse(text, out _, out _, out _));
    }

    [Fact]
    public void Service_corrige_l_heure_et_refuse_loin_de_la_planete()
    {
        using var service = new DesignPlayerPositionService(new DesignNetworkTimeService());
        var rejected = new List<string>();
        service.CopyRejected += (_, m) => rejected.Add(m);
        var pc = new DateTime(2026, 12, 21, 9, 34, 31, 580, DateTimeKind.Utc);
        const string copy = "Coordinates: x:6469965360.853009 y:-3794994650.047385 z:534258.843897";

        Assert.Null(service.Process(copy, pc)); // repère pas encore chargé
        service.Frame = Delivered;
        Assert.Null(service.Process("du texte", pc));
        Assert.Null(service.Process("Coordinates: x:0 y:0 z:0", pc)); // à 7 500 000 km du centre
        var p = service.Process(copy, pc);

        Assert.Equal(2, rejected.Count);
        Assert.NotNull(p);
        Assert.Equal(pc.AddMilliseconds(-438), p.Utc); // horloge du PC en avance de 0,438 s
        Assert.True(p.ClockSynchronized);
        Assert.InRange(Dist(p.X, p.Y, p.Z, 842_813.7, -75_395.4, 534_259.7), 0, 10);
        Assert.InRange(p.Latitude, 32, 33);
        Assert.Single(service.History);
    }

    [Fact]
    public void Ecart_SNTP()
    {
        var t0 = new DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc);
        var reply = new byte[48];
        reply[1] = 2; // strate
        WriteTimestamp(reply.AsSpan(32), t0.AddMilliseconds(1010)); // reçu par le serveur
        WriteTimestamp(reply.AsSpan(40), t0.AddMilliseconds(1011)); // renvoyé
        var (offset, rtt) = SntpNetworkTimeService.ComputeOffset(reply, t0, t0.AddMilliseconds(21));
        Assert.Equal(1000, offset.TotalMilliseconds, 0.01);
        Assert.Equal(20, rtt.TotalMilliseconds, 0.01);
        reply[1] = 0;
        Assert.Throws<InvalidDataException>(() => SntpNetworkTimeService.ComputeOffset(reply, t0, t0));
    }

    private static void WriteTimestamp(Span<byte> b, DateTime utc)
    {
        var ticks = (utc - new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks;
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)(ticks / TimeSpan.TicksPerSecond));
        BinaryPrimitives.WriteUInt32BigEndian(b[4..], (uint)Math.Round(ticks % TimeSpan.TicksPerSecond * 4294967296.0 / TimeSpan.TicksPerSecond));
    }
}
