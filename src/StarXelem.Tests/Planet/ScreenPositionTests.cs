using System.Globalization;
using Avalonia;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;
using StarXelem.Services.Scan;
using StarXelem.Services.Telemetry;

namespace StarXelem.Tests.Planet;

/// <summary>
/// Lecture de la position affichée par <c>r_DisplayInfo 1</c>. Images tirées de vraies captures (coin en haut à droite, 600 × 240) ; seule la
/// ligne utile est gardée, le reste est noirci. « vu_par_les_modeles » : la capture a servi à fabriquer les modèles de caractères.
/// </summary>
public class ScreenPositionTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Planet", "DisplayInfo");
    private static readonly DisplayInfoReader Reader = new();

    public static TheoryData<string, string> Captures()
    {
        var data = new TheoryData<string, string>();
        foreach (var line in File.ReadLines(Path.Combine(Folder, "attendu.csv")).Skip(1))
        {
            var parts = line.Split(';');
            data.Add(parts[0], parts[1]);
        }
        return data;
    }

    private static SKBitmap Load(string file)
    {
        using var source = SKBitmap.Decode(Path.Combine(Folder, file));
        return source.Copy(SKColorType.Bgra8888);
    }

    private static DisplayInfoReading? Read(string file)
    {
        using var bitmap = Load(file);
        return Reader.Read(ScreenPositionService.ToGray(bitmap, new Vector(1, 1)));
    }

    [Theory]
    [MemberData(nameof(Captures))]
    public void Position_lue_sur_une_capture(string file, string expected)
    {
        var reading = Read(file);
        Assert.NotNull(reading);
        Assert.Equal(expected, reading.Text);
        var km = expected.Split(' ').Select(t => double.Parse(t[..^2], CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(km[0] * 1000, reading.X, 3);
        Assert.Equal(km[1] * 1000, reading.Y, 3);
        Assert.Equal(km[2] * 1000, reading.Z, 3);
    }

    /// <summary>Sans texte, ou au menu (la zone est « Root », pas « nyx1 ») : rien, jamais une position fausse.</summary>
    [Theory]
    [InlineData("sans-texte-05.png")]
    [InlineData("sans-texte-06.png")]
    [InlineData("menu-1080p.png")]
    [InlineData("menu-1440p.png")]
    public void Rien_sans_la_ligne_nyx1(string file) => Assert.Null(Read(file));

    /// <summary>Jeu réglé en 1920 × 1080 et étiré sur un écran 4K : le texte est deux fois plus gros.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(1.5)]
    public void Image_du_jeu_agrandie(double factor)
    {
        using var bitmap = Load("nyx1-00.png");
        using var stretched = bitmap.Resize(new SKSizeI((int)(bitmap.Width * factor), (int)(bitmap.Height * factor)), new SKSamplingOptions(SKFilterMode.Linear));
        Assert.Equal("842.8137km -75.3954km 534.2597km", Reader.Read(ScreenPositionService.ToGray(stretched, new Vector(factor, factor)))?.Text);
    }

    [Fact]
    public void Echelles_essayees()
    {
        var none = new Vector(1, 1);
        Assert.Equal([none], ScreenPositionService.Scales(new PixelSize(3840, 2160), new PixelSize(3840, 2160)));
        Assert.Equal([new Vector(2, 2), none], ScreenPositionService.Scales(new PixelSize(3840, 2160), new PixelSize(1920, 1080)));
        Assert.Equal([none], ScreenPositionService.Scales(new PixelSize(2560, 1440), null));
    }

    private sealed class FakeTime : TimeProvider
    {
        private long _ticks = 1;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Add(double seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }

    /// <summary>Écran 4K dont le coin en haut à droite est l'image donnée ; sans image, le jeu n'est pas lancé.</summary>
    private sealed class FakeCapture : IScreenCaptureService
    {
        public string? File { get; set; }

        public Task<CapturedFrame?> CaptureGameWindowAsync(CancellationToken ct = default) => Task.FromResult<CapturedFrame?>(null);

        public Task<GameRegionCapture?> CaptureGameRegionAsync(Func<PixelSize, PixelRect> region, CancellationToken ct = default)
        {
            if (File is null)
            {
                return Task.FromResult<GameRegionCapture?>(null);
            }
            var client = new PixelSize(3840, 2160);
            var area = region(client);
            Assert.Equal(new PixelRect(3240, 0, 600, 240), area);
            return Task.FromResult<GameRegionCapture?>(new GameRegionCapture(Load(File), area, client));
        }
    }

    private static (ScreenPositionService Service, FakeCapture Capture, FakeTime Time, DesignPlayerPositionService Position) Create()
    {
        var (capture, time) = (new FakeCapture(), new FakeTime());
        var position = new DesignPlayerPositionService(new DesignNetworkTimeService());
        var service = new ScreenPositionService(capture, new DesignGameTelemetryProfileService(), position, new DesignSettingsService(),
            NullLogger<ScreenPositionService>.Instance, time);
        return (service, capture, time, position);
    }

    [Fact]
    public async Task Lecture_publiee_puis_illisible_apres_10_s()
    {
        var token = TestContext.Current.CancellationToken;
        var (service, capture, time, position) = Create();
        await service.ReadOnceAsync(token);
        Assert.Equal(ScreenReadStatus.GameNotFound, service.Status);
        Assert.Null(position.Last);

        capture.File = "nyx1-07.png";
        await service.ReadOnceAsync(token);
        Assert.Equal(ScreenReadStatus.Reading, service.Status);
        Assert.Equal(new PixelRect(3240, 0, 600, 240), service.ReadArea);
        Assert.Equal(PlayerPositionSource.Screen, position.Last!.Source);
        Assert.Equal(-977_795.9, position.Last.X, 3);

        capture.File = "sans-texte-05.png";
        time.Add(9);
        await service.ReadOnceAsync(token);
        Assert.Equal(ScreenReadStatus.Reading, service.Status);
        time.Add(2);
        await service.ReadOnceAsync(token);
        Assert.Equal(ScreenReadStatus.Unreadable, service.Status);
        Assert.Equal(-977_795.9, position.Last.X, 3);

        capture.File = "nyx1-08.png";
        await service.ReadOnceAsync(token);
        Assert.Equal(ScreenReadStatus.Reading, service.Status);
        // 19 m plus loin : la position change, pas le trajet
        Assert.Equal(-977_795.6, position.Last.X, 3);
        Assert.Single(position.History);
    }

    [Fact]
    public async Task Saut_impossible_a_confirmer_par_une_deuxieme_lecture()
    {
        var token = TestContext.Current.CancellationToken;
        var (service, capture, time, position) = Create();
        capture.File = "nyx1-07.png";
        await service.ReadOnceAsync(token);
        time.Add(1);
        capture.File = "nyx1-03.png"; // de l'autre côté de la planète
        await service.ReadOnceAsync(token);
        Assert.Equal(-977_795.9, position.Last!.X, 3);
        time.Add(1);
        await service.ReadOnceAsync(token);
        Assert.Equal(413_592.7, position.Last.X, 3);
        Assert.Equal(2, position.History.Count);
    }

    /// <summary>Capture lente : retient chaque lecture un moment, sans tenir compte de l'arrêt, et compte celles qui se croisent.</summary>
    private sealed class SlowCapture : IScreenCaptureService
    {
        private int _running;

        public int Started;
        public int MaxTogether;

        public Task<CapturedFrame?> CaptureGameWindowAsync(CancellationToken ct = default) => Task.FromResult<CapturedFrame?>(null);

        public async Task<GameRegionCapture?> CaptureGameRegionAsync(Func<PixelSize, PixelRect> region, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Started);
            var together = Interlocked.Increment(ref _running);
            MaxTogether = Math.Max(MaxTogether, together);
            await Task.Delay(50, CancellationToken.None);
            Interlocked.Decrement(ref _running);
            return null;
        }
    }

    /// <summary>Changer le rythme relance la lecture : l'ancienne boucle finit avant que la nouvelle commence.</summary>
    [Fact]
    public async Task Relances_sans_lectures_croisees()
    {
        var token = TestContext.Current.CancellationToken;
        var capture = new SlowCapture();
        using var service = new ScreenPositionService(capture, new DesignGameTelemetryProfileService(), new DesignPlayerPositionService(new DesignNetworkTimeService()),
            new DesignSettingsService(), NullLogger<ScreenPositionService>.Instance, TimeProvider.System);
        await service.SetEnabledAsync(true);
        foreach (var seconds in new[] { 2, 5, 1 })
        {
            var before = Volatile.Read(ref capture.Started);
            while (Volatile.Read(ref capture.Started) == before)
            {
                await Task.Delay(5, token);
            }
            await service.SetIntervalAsync(seconds);
        }
        await service.SetEnabledAsync(false);
        Assert.InRange(capture.Started, 3, 4);
        Assert.Equal(1, capture.MaxTogether);
    }

    [Fact]
    public void Trajet_un_point_tous_les_100_m()
    {
        using var position = new DesignPlayerPositionService(new DesignNetworkTimeService());
        for (var i = 0; i <= 25; i++)
        {
            position.Publish(1_000_000, i * 10, 0, DateTime.UtcNow);
        }
        Assert.Equal([0d, 100, 200], position.History.Select(p => p.Y));
        Assert.Equal(250, position.Last!.Y);
    }

    [Fact]
    public void Overlay_distance_parcourue_masquee_sous_le_rythme_plus_2_s()
    {
        const double r = 1_000_000;
        var now = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var target = new PlanetMapTarget("Savrilium", r, 5_000, 0, null, null);
        var player = new PlayerPosition(double.NaN, double.NaN, double.NaN, now, true, r, 0, 0, r) { Source = PlayerPositionSource.Screen };
        var estimate = new PositionEstimate(player, r, 600, 0, 600, EstimateStop.None);
        PlanetOverlayState At(double age, ScreenReadStatus status = ScreenReadStatus.Reading, PositionEstimate? e = null) =>
            PlanetOverlayState.Build(target, player, 90, now.AddSeconds(age), true, e ?? estimate, new ScreenReadInfo(TimeSpan.FromSeconds(1), status));

        var fresh = At(2.9);
        Assert.Equal("", fresh.TravelledText);
        Assert.False(fresh.IsEstimated);
        Assert.Equal("Position lue à l'écran", fresh.Note);
        // l'estimation suit quand même le mouvement entre deux lectures
        Assert.Equal(4.4.ToString("N2"), fresh.TabValue);

        var late = At(3);
        Assert.Equal("600 m", late.TravelledText);
        Assert.True(late.IsEstimated);
        Assert.Contains("r_DisplayInfo 1", At(11, ScreenReadStatus.Unreadable).Note);

        // vitesse absente (à pied, télémétrie coupée) : sans gravité tant que l'écran est lu
        var stopped = estimate with { Stop = EstimateStop.NoSpeed };
        Assert.Equal(PlanetOverlayKind.Guiding, At(1, e: stopped).Kind);
        Assert.Equal(PlanetOverlayKind.OldPosition, At(5, e: stopped).Kind);
        Assert.Contains("r_DisplayInfo 1", PlanetOverlayState.Build(target, null, null, now, true, null,
            new ScreenReadInfo(TimeSpan.FromSeconds(1), ScreenReadStatus.Unreadable)).Note);
    }
}
