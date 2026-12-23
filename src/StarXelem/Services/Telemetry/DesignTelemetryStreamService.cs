using System.Runtime.CompilerServices;
using Sc.Game.Telemetry.V1;

namespace StarXelem.Services.Telemetry;

/// <summary>
/// Source de démonstration pour le mode design : une trame fictive toutes les 200 ms, avec un événement de temps en temps.
/// </summary>
public class DesignTelemetryStreamService : ITelemetryStreamService
{
    public string Address => "démonstration";

    public async IAsyncEnumerable<TelemetryStreamResponse> ReadFramesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var tick = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            yield return CreateSampleFrame(tick++);
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Trame fictive proche de ce qu'envoie le jeu en vol, utilisée aussi par les données de design.</summary>
    public static TelemetryStreamResponse CreateSampleFrame(int tick = 0)
    {
        var frame = new TelemetryStreamResponse
        {
            Vehicle = new VehicleFrame
            {
                State = new VehicleState
                {
                    Name = "Cutlass Black",
                    ClassName = "DRAK_Cutlass_Black",
                    Manufacturer = "Drake Interplanetary",
                    Type = VehicleType.Spaceship,
                    LightsEnabled = true,
                    Health = 0.94f,
                    MasterMode = new VehicleMasterModeState { Mode = VehicleMasterMode.Navigation, Spooled = true },
                    Shields = new VehicleShields { Level = 0.88f, Faces = { 1f, 0.76f } },
                    QuantumTravel = new VehicleQuantumTravel
                    {
                        State = QuantumTravelState.Aligning,
                        SpoolRatio = 1f,
                        CalibrationRatio = 0.45f,
                        Destination = new LocationName { Id = "stanton_2_crusader", DisplayName = "Crusader" },
                        EtaSeconds = 312f,
                        RemainingDistanceM = 18_962_000_000d,
                    },
                    Doors = new VehicleDoorState
                    {
                        OpenState = VehicleDoorState.Types.DoorOpenState.Closed,
                        LockState = VehicleDoorState.Types.DoorLockState.Locked,
                    },
                    Annunciators = new VehicleAnnunciator
                    {
                        Pwr = VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                        Wpn = VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                        Thr = VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                        Shld = VehicleAnnunciator.Types.AnnunciatorState.MinorOn,
                        Cool = VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                        Qdrv = VehicleAnnunciator.Types.AnnunciatorState.Off,
                        Radr = VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                        Prox = VehicleAnnunciator.Types.AnnunciatorState.Off,
                        Hit = VehicleAnnunciator.Types.AnnunciatorState.MajorFlashing,
                        Misl = VehicleAnnunciator.Types.AnnunciatorState.Off,
                    },
                    Flight = new VehicleFlight
                    {
                        State = new VehicleFlightState
                        {
                            IsLanded = false,
                            Gear = VehicleComponentDeploymentState.Retracted,
                            Vtol = VehicleComponentDeploymentState.Unspecified,
                            Transformation = VehicleComponentDeploymentState.Unspecified,
                        },
                        Settings = new VehicleFlightSettings
                        {
                            IfcsCoupled = new Availability { Enabled = true, Active = true },
                            IfcsEsp = new Availability { Enabled = true, Active = true },
                            IfcsGSafe = new Availability { Enabled = true, Active = true },
                            IfcsCruiseMode = new Availability { Enabled = true, Active = false },
                            IfcsSpeedLimiter = new Availability { Enabled = true, Active = true },
                            IfcsProximityAssist = new Availability { Enabled = true, Active = false },
                            AdvancedHudEnabledScm = true,
                        },
                        Instruments = new VehicleFlightInstruments
                        {
                            Speed = 182.4f + tick % 10,
                            HydrogenFuel = 0.83f,
                            QuantumFuel = 0.61f,
                            GMeter = new Gauge { Current = 1.4f, Max = 9f },
                            Boost = new VehicleThrusterBoost { Engaged = false, Output = 0f, Reserves = 0.92f },
                            Altitude = 1520f,
                            RadarAltitude = 1388f,
                            VerticalSpeedIndicator = -3.2f,
                            AtmosphericDensity = 0.71f,
                            Heading = 274f,
                        },
                    },
                    Power = new VehiclePowerState
                    {
                        Powerplants = true, Engines = true, Weapons = true, Coolers = true, LifeSupport = true,
                        GravityGenerators = true, Sensors = true, ShieldGenerators = true, ShieldEmitters = false,
                    },
                },
            },
            Weapons = new WeaponsFrame
            {
                Settings = new WeaponsSettings { UseLagPips = true, GimbalsLocked = false },
                PresetIndex = 1,
                PresetName = "Groupe 1",
                Weapons =
                {
                    new WeaponState { Name = "CF-337 Panther", IsPowered = true, ReadyToFire = true, ContainedInPreset = true },
                    new WeaponState { Name = "CF-337 Panther", IsPowered = true, ReadyToFire = false, ContainedInPreset = true },
                },
                Countermeasures =
                {
                    new Countermeasures { Type = Countermeasures.Types.CountermeasureType.Decoy, Amount = 24 },
                    new Countermeasures { Type = Countermeasures.Types.CountermeasureType.Noise, Amount = 6 },
                },
            },
            Actor = new ActorFrame
            {
                Vitals = new ActorVitals
                {
                    Health = new Gauge { Current = 87f, Max = 100f },
                    Oxygen = new Gauge { Current = 100f, Max = 100f },
                    Hunger = new Gauge { Current = 42f, Max = 100f },
                    Thirst = new Gauge { Current = 35f, Max = 100f },
                    BodyTemperature = new Gauge { Current = 37f, Max = 40f },
                    HeartRate = 78f,
                    Gravity = 1f,
                    Pressure = 101f,
                },
                State = new ActorState
                {
                    Locomotion = ActorLocomotionState.Seated,
                    CrewRole = ActorCrewRole.Pilot,
                    SeatName = "Siège pilote",
                    UecBalance = 1_254_300,
                    PlayerName = "Pilote_Demo",
                    CrimeStat = 1,
                    OperatorMode = ActorOperatorMode.QuantumNavigation,
                    Location = new ActorLocation
                    {
                        Hierarchy = { new LocationName { DisplayName = "Stanton" }, new LocationName { DisplayName = "Hurston" }, new LocationName { DisplayName = "Everus Harbor" } },
                        Jurisdiction = new LocationName { DisplayName = "Hurston Dynamics" },
                        ArmisticeZone = true,
                    },
                    TrackedContract = new ActorContract
                    {
                        Revision = 1,
                        Details = new ContractDetails
                        {
                            Title = "Livraison de marchandises vers Port Tressler",
                            GiverName = "Covalex Shipping",
                            CurrentObjective = new ContractObjective { Text = "Récupérer les caisses au comptoir de fret" },
                            ObjectivesCompleted = 1,
                            ObjectivesTotal = 3,
                            EndsAtUnixMs = DateTimeOffset.Now.AddMinutes(95).ToUnixTimeMilliseconds(),
                        },
                    },
                },
                Environment = new ActorEnvironment { ExternalTemperature = -12.5f, AmbientRadiationRate = 0.02f, BreathableAtmosphere = false },
            },
            ForceFeedback = new ForceFeedbackFrame { Gunfire = 0f, StickShaker = 0.1f },
            Turret = new TurretFrame { LightAmplification = false },
        };

        if (tick % 25 == 5)
        {
            frame.Events = new EventsFrame { Events = { new GameEvent { Type = GameEvent.Types.GameEventType.ActorEnterSeat } } };
        }

        return frame;
    }
}
