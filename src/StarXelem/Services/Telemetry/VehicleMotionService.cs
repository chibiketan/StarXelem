using Microsoft.Extensions.Logging;
using Sc.Game.Telemetry.V1;

namespace StarXelem.Services.Telemetry;

/// <summary>Lit le cap et la vitesse dans le flux de télémétrie ; la télémétrie est facultative, un échec de connexion n'est donc que journalisé.</summary>
public sealed class VehicleMotionService(ITelemetryStreamService stream, ILogger<VehicleMotionService> logger) : IVehicleMotionService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>Sans nouvelle trame pendant ce temps, le cap n'est plus affiché.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(2);

    private readonly Lock _lock = new();
    private CancellationTokenSource? _cts;
    private double? _heading;
    private long _receivedAt;

    public double? Heading
    {
        get
        {
            lock (_lock)
            {
                return _heading is not null && TimeProvider.System.GetElapsedTime(_receivedAt) <= MaxAge ? _heading : null;
            }
        }
    }

    public event EventHandler<VehicleMotionSample>? SampleReceived;

    public void Start()
    {
        if (_cts is not null)
        {
            return;
        }
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(token), CancellationToken.None);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        Set(null);
    }

    /// <summary>Cap ramené entre 0 et 360°, ou <c>null</c> si la valeur n'est pas un angle (le jeu envoie <c>float.MaxValue</c> pour « absent »).</summary>
    internal static double? Normalize(float? heading) =>
        heading is { } h && float.IsFinite(h) && Math.Abs(h) <= 720 ? ((double)h % 360 + 360) % 360 : null;

    /// <summary>Vitesse en m/s, ou <c>null</c> si la valeur est absente (<c>float.MaxValue</c>) ou invraisemblable.</summary>
    private static double? Velocity(float? value) => value is { } v && float.IsFinite(v) && Math.Abs(v) < 1e9 ? v : null;

    /// <summary>Mouvement contenu dans une trame.</summary>
    internal static VehicleMotionSample Read(TelemetryStreamResponse frame)
    {
        var state = frame.Vehicle?.State;
        var instruments = state?.Flight?.Instruments;
        return new VehicleMotionSample(
            instruments is not null || !string.IsNullOrEmpty(state?.ClassName),
            Velocity(instruments?.Speed), Velocity(instruments?.VerticalSpeedIndicator), Normalize(instruments?.Heading),
            state?.QuantumTravel?.State == QuantumTravelState.Traveling);
    }

    private async Task RunAsync(CancellationToken token)
    {
        string? lastError = null;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await foreach (var frame in stream.ReadFramesAsync(token).ConfigureAwait(false))
                {
                    lastError = null;
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }
                    var sample = Read(frame);
                    Set(sample.Heading);
                    SampleReceived?.Invoke(this, sample);
                }
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // le type seul : une cause qui se répète toutes les 10 s n'est notée qu'une fois
                var error = e is TelemetrySetupException ? e.Message : e.GetType().Name;
                if (error != lastError)
                {
                    logger.LogInformation("Télémétrie du jeu indisponible, overlay sans cap ni vitesse du vaisseau : {Error}", error);
                    lastError = error;
                }
            }
            try
            {
                await Task.Delay(RetryDelay, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Set(double? heading)
    {
        lock (_lock)
        {
            _heading = heading;
            _receivedAt = TimeProvider.System.GetTimestamp();
        }
    }

    public void Dispose() => Stop();
}

/// <summary>Cap et vitesse fixes : mode design, et captures d'écran (<c>--map-heading</c>, <c>--map-speed</c>).</summary>
public sealed class FixedVehicleMotionService(double? heading, double? speed = null) : IVehicleMotionService
{
    private Timer? _timer;

    public double? Heading => heading;

    public event EventHandler<VehicleMotionSample>? SampleReceived;

    public void Start()
    {
        if (speed is not null)
        {
            _timer ??= new Timer(_ => SampleReceived?.Invoke(this, new VehicleMotionSample(true, speed, 0, heading, false)), null, 0, 50);
        }
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose() => Stop();
}
