using StarXelem.Services.Planet.Map;
using StarXelem.Services.Position;
using StarXelem.Services.Telemetry;

namespace StarXelem.Services.Planet.Overlay;

/// <summary>Raison de l'arrêt d'une estimation.</summary>
public enum EstimateStop
{
    /// <summary>L'estimation est en cours.</summary>
    None,

    /// <summary>La vitesse n'arrive plus : télémétrie coupée ou véhicule sans vitesse.</summary>
    NoSpeed,

    LeftVehicle,

    QuantumTravel,
}

/// <summary>Position estimée depuis un relevé.</summary>
/// <param name="Origin">Relevé <c>/showlocation</c> d'où part l'estimation.</param>
/// <param name="X">Position estimée, en mètres (repère <c>nyx1</c>).</param>
/// <param name="Travelled">Distance parcourue depuis le relevé, en mètres.</param>
/// <param name="Stop">Raison de l'arrêt : la position est alors figée jusqu'au prochain relevé.</param>
public sealed record PositionEstimate(PlayerPosition Origin, double X, double Y, double Z, double Travelled, EstimateStop Stop);

/// <summary>
/// Estime la position du joueur entre deux copies <c>/showlocation</c>, avec la vitesse et le cap de la télémétrie. Le cap est celui du nez, pas
/// du déplacement : un vol en crabe ou en marche arrière fausse la position, mais pas la distance parcourue.
/// </summary>
public sealed class PlayerPositionEstimator
{
    /// <summary>Une coupure plus courte est comblée ; au-delà, l'estimation s'arrête jusqu'au prochain relevé (choix du 2026-12-23).</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(2);

    private readonly record struct Motion(double Speed, double VerticalSpeed, double Heading);

    private readonly TimeProvider _time;
    private readonly Lock _lock = new();

    private PlayerPosition? _origin;
    private double _x, _y, _z, _travelled;
    private EstimateStop _stop;

    /// <summary>Une vitesse a été reçue depuis le relevé.</summary>
    private bool _started;

    /// <summary>Dernier mouvement connu et instant jusqu'auquel le trajet est compté.</summary>
    private Motion? _motion;
    private long _motionAt;

    /// <summary>Dernière trame reçue, avec ou sans véhicule.</summary>
    private long? _frameAt;
    private bool _hasVehicle;

    public PlayerPositionEstimator(IPlayerPositionService position, IVehicleMotionService motion, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        position.PositionReceived += (_, p) => Reset(p);
        motion.SampleReceived += (_, sample) => Add(sample);
    }

    /// <summary>Estimation depuis le dernier relevé ; <c>null</c> si aucune vitesse n'a été reçue depuis.</summary>
    public PositionEstimate? Current
    {
        get
        {
            lock (_lock)
            {
                CheckGap(_time.GetTimestamp());
                return _origin is not null && _started ? new PositionEstimate(_origin, _x, _y, _z, _travelled, _stop) : null;
            }
        }
    }

    private void Reset(PlayerPosition position)
    {
        lock (_lock)
        {
            var now = _time.GetTimestamp();
            _origin = position;
            (_x, _y, _z) = (position.X, position.Y, position.Z);
            _travelled = 0;
            _stop = EstimateStop.None;
            _started = _motion is not null && !IsOver(_motionAt, now);
            if (!_started)
            {
                _motion = null;
            }
            _motionAt = now;
        }
    }

    private void Add(VehicleMotionSample sample)
    {
        lock (_lock)
        {
            var now = _time.GetTimestamp();
            CheckGap(now);
            _frameAt = now;
            _hasVehicle = sample.HasVehicle;
            if (sample.IsQuantumTravel)
            {
                Halt(EstimateStop.QuantumTravel);
                return;
            }
            if (sample.Speed is not { } speed || sample.Heading is not { } heading)
            {
                // à pied avant le départ : on attend le vaisseau sans rien perdre
                if (!_started && !sample.HasVehicle)
                {
                    _motionAt = now;
                }
                return;
            }

            var motion = new Motion(Math.Abs(speed), sample.VerticalSpeed ?? 0, heading);
            if (_origin is not null && _stop == EstimateStop.None)
            {
                Advance(_motion ?? motion, motion, _time.GetElapsedTime(_motionAt, now).TotalSeconds);
                _started = true;
            }
            _motion = motion;
            _motionAt = now;
        }
    }

    /// <summary>Avance avec la moyenne des deux mouvements et le cap du plus récent.</summary>
    private void Advance(Motion from, Motion to, double seconds)
    {
        var distance = (from.Speed + to.Speed) / 2 * seconds;
        var vertical = Math.Clamp((from.VerticalSpeed + to.VerticalSpeed) / 2 * seconds, -distance, distance);
        var horizontal = Math.Sqrt(distance * distance - vertical * vertical);
        (_x, _y, _z) = PlanetMapGeo.Move(_x, _y, _z, to.Heading, horizontal, vertical);
        _travelled += distance;
    }

    /// <summary>Arrête l'estimation si aucune vitesse n'est arrivée depuis plus de <see cref="MaxGap"/>.</summary>
    private void CheckGap(long now)
    {
        if (_origin is null || _stop != EstimateStop.None || !IsOver(_motionAt, now))
        {
            return;
        }
        var isOnFoot = _frameAt is { } at && !IsOver(at, now) && !_hasVehicle;
        Halt(isOnFoot ? EstimateStop.LeftVehicle : EstimateStop.NoSpeed);
    }

    private void Halt(EstimateStop reason)
    {
        _motion = null;
        if (_origin is not null && _stop == EstimateStop.None)
        {
            _stop = reason;
        }
    }

    private bool IsOver(long from, long to) => _time.GetElapsedTime(from, to) > MaxGap;
}
