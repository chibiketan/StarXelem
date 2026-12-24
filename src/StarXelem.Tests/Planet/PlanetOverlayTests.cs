using Avalonia.Input;
using StarXelem.Services;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position;
using StarXelem.Services.Scan;
using StarXelem.Services.Telemetry;
using StarXelem.ViewModels;

namespace StarXelem.Tests.Planet;

/// <summary>Overlay de guidage de la carte : contenu, cap du vaisseau et déclencheurs. Sans p4k.</summary>
public class PlanetOverlayTests
{
    private const double R = 1_000_000;
    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Joueur à l'équateur, longitude 0 ; cible 0,1° plus à l'est (≈ 1,75 km) et 100 m plus haut.</summary>
    private static readonly PlanetMapTarget East = new("Savrilium · 4 rochers prévus",
        (R + 100) * Math.Cos(0.1 * Math.PI / 180), (R + 100) * Math.Sin(0.1 * Math.PI / 180), 0, null, null);

    private static PlayerPosition Player(double ageSeconds, bool synchronized = true) =>
        new(0, 0, 0, Now.AddSeconds(-ageSeconds), synchronized, R, 0, 0, R);

    [Fact]
    public void Sans_cible_puis_sans_position()
    {
        var none = PlanetOverlayState.Build(null, Player(5), 10, Now, true);
        Assert.Equal(PlanetOverlayKind.NoTarget, none.Kind);
        Assert.Null(none.TargetHeading);

        var waiting = PlanetOverlayState.Build(East, null, 10, Now, true);
        Assert.Equal(PlanetOverlayKind.Waiting, waiting.Kind);
        Assert.Contains("/showlocation", waiting.Note);
        Assert.Contains("arrêtée", PlanetOverlayState.Build(East, null, null, Now, false).Note);
    }

    [Fact]
    public void Distance_cap_denivele_et_sens_a_tourner()
    {
        var s = PlanetOverlayState.Build(East, Player(12), 55, Now, true);
        Assert.Equal(PlanetOverlayKind.Guiding, s.Kind);
        Assert.Equal((1.75).ToString("N2"), s.TabValue);
        Assert.Equal("km", s.TabUnit);
        Assert.Equal(90, s.TargetHeading!.Value, 3);
        Assert.Equal(35, s.Turn!.Value, 3);
        Assert.Equal("Tourner de 35° à droite", s.TurnText);
        Assert.Equal("+100 m", s.ElevationText);
        Assert.Equal("Position d'il y a 12 s", s.Note);
    }

    [Theory]
    [InlineData(350, 10, 20)]
    [InlineData(10, 350, -20)]
    [InlineData(0, 180, -180)]
    [InlineData(90, 90, 0)]
    public void Le_plus_petit_angle_de_part_et_d_autre_du_nord(double from, double to, double expected) =>
        Assert.Equal(expected, PlanetOverlayState.TurnAngle(from, to), 9);

    [Fact]
    public void Droit_devant_et_sans_telemetrie()
    {
        var ahead = PlanetOverlayState.Build(East, Player(1), 91, Now, true);
        Assert.Equal("Droit devant", ahead.TurnText);
        Assert.True(ahead.IsAhead);
        var left = PlanetOverlayState.Build(East, Player(1), 180, Now, true);
        Assert.Equal("Tourner de 90° à gauche", left.TurnText);
        Assert.False(left.IsAhead);
        var s = PlanetOverlayState.Build(East, Player(1), null, Now, true);
        Assert.Null(s.Turn);
        Assert.False(s.IsAhead);
        Assert.EndsWith("sans télémétrie", s.Note);
    }

    [Fact]
    public void Position_ancienne_apres_60_s_et_horloge_du_PC_signalee()
    {
        Assert.Equal(PlanetOverlayKind.Guiding, PlanetOverlayState.Build(East, Player(60), null, Now, true).Kind);
        var old = PlanetOverlayState.Build(East, Player(250), 0, Now, true);
        Assert.Equal(PlanetOverlayKind.OldPosition, old.Kind);
        Assert.Equal("Position d'il y a 4 min : refaites /showlocation", old.Note);
        Assert.Contains("heure du PC", PlanetOverlayState.Build(East, Player(5, synchronized: false), 0, Now, true).Note);
    }

    [Theory]
    [InlineData(269f, 269d)]
    [InlineData(-90f, 270d)]
    [InlineData(360f, 0d)]
    [InlineData(float.MaxValue, null)]
    [InlineData(float.NaN, null)]
    [InlineData(null, null)]
    public void Cap_de_la_telemetrie(float? raw, double? expected) => Assert.Equal(expected, VehicleMotionService.Normalize(raw));

    [Fact]
    public void Avancer_au_cap_puis_monter()
    {
        // 10° de latitude nord, longitude 20° : le cap et la distance relus sont ceux demandés
        double lat = 10 * Math.PI / 180, lon = 20 * Math.PI / 180;
        double x = R * Math.Cos(lat) * Math.Cos(lon), y = R * Math.Cos(lat) * Math.Sin(lon), z = R * Math.Sin(lat);
        foreach (var heading in new[] { 0d, 37, 90, 201, 315 })
        {
            var (mx, my, mz) = PlanetMapGeo.Move(x, y, z, heading, 50_000, 300);
            Assert.Equal(R + 300, Math.Sqrt(mx * mx + my * my + mz * mz), 3);
            Assert.Equal(0, PlanetOverlayState.TurnAngle(heading, PlanetMapGeo.Heading(x, y, z, mx, my, mz)), 6);
            var angle = Math.Acos((x * mx + y * my + z * mz) / (R * (R + 300)));
            Assert.Equal(50_000, angle * R, 1);
        }
    }

    [Fact]
    public void Lecture_du_mouvement_dans_une_trame()
    {
        var frame = DesignTelemetryStreamService.CreateSampleFrame();
        var sample = VehicleMotionService.Read(frame);
        Assert.True(sample.HasVehicle);
        Assert.Equal(182.4, sample.Speed!.Value, 3);
        Assert.Equal(-3.2, sample.VerticalSpeed!.Value, 3);
        Assert.Equal(274, sample.Heading);
        Assert.False(sample.IsQuantumTravel);

        frame.Vehicle.State.QuantumTravel.State = Sc.Game.Telemetry.V1.QuantumTravelState.Traveling;
        frame.Vehicle.State.Flight.Instruments.Speed = float.MaxValue;
        sample = VehicleMotionService.Read(frame);
        Assert.True(sample.IsQuantumTravel);
        Assert.Null(sample.Speed);

        Assert.Equal(default, VehicleMotionService.Read(new Sc.Game.Telemetry.V1.TelemetryStreamResponse()));
    }

    [Fact]
    public void Estimation_en_vol_droit_vers_la_cible()
    {
        var flight = new Flight();
        Assert.Null(flight.Estimator.Current);
        flight.Frame(100);
        var origin = flight.Reading();
        // 10 s à 100 m/s vers l'est, à 20 trames par seconde
        flight.Fly(100, 90, seconds: 10);
        var e = flight.Estimator.Current!;
        Assert.Same(origin, e.Origin);
        Assert.Equal(EstimateStop.None, e.Stop);
        Assert.Equal(1000, e.Travelled, 3);
        Assert.Equal(1000, PlanetMapGeo.Distance(origin.X, origin.Y, origin.Z, e.X, e.Y, e.Z), 2);

        // le relevé est vieux de plus de 60 s, mais l'estimation est suivie : pas d'avertissement
        var s = PlanetOverlayState.Build(East, origin, 90, origin.Utc.AddMinutes(6), true, e);
        Assert.Equal(PlanetOverlayKind.Guiding, s.Kind);
        Assert.True(s.IsEstimated);
        Assert.Equal(("752", "m"), (s.TabValue, s.TabUnit));
        Assert.Equal($"{1.0:N1} km", s.TravelledText);
        Assert.Equal("Relevé il y a 6 min", s.Note);
    }

    [Fact]
    public void Montee_retiree_de_la_distance_au_sol()
    {
        var flight = new Flight();
        flight.Frame(50, vertical: 30);
        var origin = flight.Reading();
        flight.Fly(50, 0, seconds: 10, vertical: 30);
        var e = flight.Estimator.Current!;
        Assert.Equal(500, e.Travelled, 3);
        Assert.Equal(R + 300, Math.Sqrt(e.X * e.X + e.Y * e.Y + e.Z * e.Z), 3);
        Assert.InRange(PlanetMapGeo.Distance(origin.X, origin.Y, origin.Z, e.X, e.Y, e.Z), 499.9, 500.1);
    }

    [Fact]
    public void Nouveau_releve_conseille_pres_de_la_cible()
    {
        var origin = Player(0);
        PositionEstimate At(double meters)
        {
            var (x, y, z) = PlanetMapGeo.Move(R, 0, 0, 90, meters, 100);
            return new PositionEstimate(origin, x, y, z, meters, EstimateStop.None);
        }
        Assert.Equal("Relevé il y a 0 s", PlanetOverlayState.Build(East, origin, 90, Now, true, At(1500)).Note);
        var near = PlanetOverlayState.Build(East, origin, 90, Now, true, At(1650));
        Assert.Equal(PlanetOverlayKind.Guiding, near.Kind);
        Assert.Equal("Relevé il y a 0 s · cible proche : refaites /showlocation", near.Note);
        Assert.Contains("écoute arrêtée", PlanetOverlayState.Build(East, origin, 90, Now, false, At(1650)).Note);
    }

    [Fact]
    public void Coupure_courte_comblee_et_longue_figee_jusqu_au_prochain_releve()
    {
        var flight = new Flight();
        flight.Frame(100);
        var origin = flight.Reading();
        flight.Fly(100, 90, seconds: 5);
        flight.Time.Advance(1.9);
        flight.Frame(100);
        Assert.Equal(690, flight.Estimator.Current!.Travelled, 3);

        flight.Time.Advance(2.1);
        var stopped = flight.Estimator.Current!;
        Assert.Equal(EstimateStop.NoSpeed, stopped.Stop);
        flight.Fly(100, 90, seconds: 5);
        Assert.Equal(stopped, flight.Estimator.Current);
        var s = PlanetOverlayState.Build(East, origin, 90, origin.Utc.AddSeconds(5), true, stopped);
        Assert.Equal(PlanetOverlayKind.OldPosition, s.Kind);
        Assert.Equal("Estimation interrompue (vitesse non reçue) : refaites /showlocation", s.Note);

        flight.Reading();
        flight.Fly(100, 90, seconds: 1);
        Assert.Equal((EstimateStop.None, 100d), (flight.Estimator.Current!.Stop, Math.Round(flight.Estimator.Current.Travelled, 3)));
    }

    [Fact]
    public void Sortie_du_vaisseau_et_voyage_quantique()
    {
        var flight = new Flight();
        flight.Frame(100);
        flight.Reading();
        flight.Fly(100, 90, seconds: 1);
        for (var i = 0; i < 50; i++)
        {
            flight.Time.Advance(0.05);
            flight.Motion.Raise(default);
        }
        Assert.Equal(EstimateStop.LeftVehicle, flight.Estimator.Current!.Stop);

        flight.Frame(100);
        flight.Reading();
        flight.Fly(100, 90, seconds: 1);
        flight.Motion.Raise(new VehicleMotionSample(true, 1e8, 0, 90, true));
        Assert.Equal((EstimateStop.QuantumTravel, 100d), (flight.Estimator.Current!.Stop, Math.Round(flight.Estimator.Current.Travelled, 3)));
    }

    [Fact]
    public void Releve_a_pied_puis_depart_et_releve_sans_telemetrie()
    {
        // à pied, les trames arrivent sans véhicule : l'estimation commence à la prise des commandes
        var flight = new Flight();
        flight.Reading();
        for (var i = 0; i < 100; i++)
        {
            flight.Time.Advance(0.05);
            flight.Motion.Raise(default);
        }
        Assert.Null(flight.Estimator.Current);
        flight.Fly(100, 90, seconds: 3);
        Assert.Equal(300, flight.Estimator.Current!.Travelled, 0);

        // aucune trame après le relevé : une partie du trajet est inconnue, on garde l'ancien affichage
        flight = new Flight();
        flight.Reading();
        flight.Time.Advance(10);
        flight.Fly(100, 90, seconds: 3);
        Assert.Null(flight.Estimator.Current);
    }

    /// <summary>Vol simulé : horloge à la main, trames et relevés envoyés à l'estimateur.</summary>
    private sealed class Flight
    {
        private readonly FakePosition _position = new();

        public Flight() => Estimator = new PlayerPositionEstimator(_position, Motion, Time);

        public ManualTime Time { get; } = new();

        public FakeMotion Motion { get; } = new();

        public PlayerPositionEstimator Estimator { get; }

        public PlayerPosition Reading() => _position.Publish();

        public void Frame(double speed, double heading = 90, double vertical = 0) => Motion.Raise(new VehicleMotionSample(true, speed, vertical, heading, false));

        public void Fly(double speed, double heading, double seconds, double vertical = 0)
        {
            for (var i = 0; i < seconds * 20; i++)
            {
                Time.Advance(0.05);
                Frame(speed, heading, vertical);
            }
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(double seconds) => _ticks += (long)Math.Round(seconds * TimeSpan.TicksPerSecond);
    }

    private sealed class FakeMotion : IVehicleMotionService
    {
        public double? Heading => null;

        public event EventHandler<VehicleMotionSample>? SampleReceived;

        public void Raise(VehicleMotionSample sample) => SampleReceived?.Invoke(this, sample);

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakePosition : IPlayerPositionService
    {
        private readonly List<PlayerPosition> _history = [];

        public StarXelem.Services.Planet.PlanetFrame? Frame { get; set; }

        public bool IsListening => true;

        public IReadOnlyList<PlayerPosition> History => _history;

        public PlayerPosition? Last => _history.LastOrDefault();

        public event EventHandler<PlayerPosition>? PositionReceived;

#pragma warning disable CS0067
        public event EventHandler<string>? CopyRejected;

        public event EventHandler? ListeningChanged;
#pragma warning restore CS0067

        public PlayerPosition Publish()
        {
            var position = Player(0);
            _history.Add(position);
            PositionReceived?.Invoke(this, position);
            return position;
        }

        public bool StartListening(out string? error)
        {
            error = null;
            return true;
        }

        public void StopListening()
        {
        }

        public PlayerPosition? Process(string? text, DateTime pcUtc) => null;

        public void Publish(double x, double y, double z, DateTime pcUtc)
        {
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task Les_deux_declencheurs_ont_leurs_propres_reglages()
    {
        var store = new MemorySettings();
        var scan = await ScanTriggerSettings.LoadAsync(store);
        var overlay = await ScanTriggerSettings.LoadAsync(store, TriggerSettingKeys.MapOverlay, ScanTriggerSettings.MapOverlayDefault);
        Assert.Equal((Key.F9, KeyModifiers.Control), (scan.Key, scan.Modifiers));
        Assert.Equal((Key.F7, KeyModifiers.Alt), (overlay.Key, overlay.Modifiers));
        Assert.False(scan.ConflictsWith(overlay));

        var stick = new JoystickBinding(Guid.NewGuid(), "Manche", 3);
        await (overlay with { Kind = ScanTriggerKind.Joystick, Joystick = stick }).SaveAsync(store, TriggerSettingKeys.MapOverlay);
        var reread = await ScanTriggerSettings.LoadAsync(store, TriggerSettingKeys.MapOverlay, ScanTriggerSettings.MapOverlayDefault);
        Assert.Equal(stick, reread.Joystick);
        Assert.Equal(scan, await ScanTriggerSettings.LoadAsync(store));
        // les noms déjà enregistrés chez les utilisateurs ne changent pas
        Assert.Equal("ScanHotkeyKey", TriggerSettingKeys.Scan.Key);
        Assert.Equal("ScanTriggerKind", TriggerSettingKeys.Scan.Kind);

        Assert.True(reread.ConflictsWith(scan with { Kind = ScanTriggerKind.Joystick, Joystick = stick }));
        Assert.False(reread.ConflictsWith(scan with { Kind = ScanTriggerKind.Joystick, Joystick = stick with { Button = 4 } }));
        Assert.False(scan.ConflictsWith(scan with { Enabled = false }));
    }

    [Fact]
    public void SCU_des_cristaux_avec_deux_decimales() => Assert.Equal((0.01).ToString("0.00"), PlanetMapTabViewModel.FormatScu(0.012));

    private sealed class MemorySettings : ISettingsService
    {
        private readonly Dictionary<string, string> _values = [];

        public Task<string?> GetAsync(string key) => Task.FromResult(_values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }

        public Task ClearAsync(string key)
        {
            _values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
