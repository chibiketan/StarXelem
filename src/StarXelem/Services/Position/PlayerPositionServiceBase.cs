using StarXelem.Services.Planet;

namespace StarXelem.Services.Position;

/// <summary>Lecture des copies, conversion de repère et historique, communs à l'écoute Windows et au mode design.</summary>
public abstract class PlayerPositionServiceBase : IPlayerPositionService
{
    private readonly INetworkTimeService _time;
    private readonly List<PlayerPosition> _history = [];
    private readonly Lock _lock = new();

    protected PlayerPositionServiceBase(INetworkTimeService time)
    {
        _time = time;
    }

    public PlanetFrame? Frame { get; set; }

    public abstract bool IsListening { get; }

    public IReadOnlyList<PlayerPosition> History
    {
        get
        {
            lock (_lock)
            {
                return [.. _history];
            }
        }
    }

    public PlayerPosition? Last { get; private set; }

    public event EventHandler<PlayerPosition>? PositionReceived;

    public event EventHandler<string>? CopyRejected;

    public event EventHandler? ListeningChanged;

    public abstract bool StartListening(out string? error);

    public abstract void StopListening();

    public PlayerPosition? Process(string? text, DateTime pcUtc)
    {
        if (!ShowLocationParser.TryParse(text, out var x, out var y, out var z))
        {
            return null;
        }
        var frame = Frame;
        if (frame is null)
        {
            RejectCopy("Le repère de la planète n'est pas encore chargé.");
            return null;
        }
        var distance = frame.DistanceToCenter(x, y, z);
        if (distance > IPlayerPositionService.MaxDistanceToCenter)
        {
            RejectCopy($"Position à {distance / 1000:N0} km du centre de la planète : le joueur n'est pas près de Nyx I.");
            return null;
        }
        var utc = _time.Correct(DateTime.SpecifyKind(pcUtc, DateTimeKind.Utc));
        var (px, py, pz) = frame.ToPlanet(x, y, z, utc);
        var position = new PlayerPosition(x, y, z, utc, _time.IsSynchronized, px, py, pz, distance);
        lock (_lock)
        {
            _history.Add(position);
            Last = position;
        }
        PositionReceived?.Invoke(this, position);
        return position;
    }

    public void Publish(double x, double y, double z, DateTime pcUtc)
    {
        var utc = _time.Correct(DateTime.SpecifyKind(pcUtc, DateTimeKind.Utc));
        // sans changement de repère, une horloge fausse ne décale pas la position : rien à signaler
        var position = new PlayerPosition(double.NaN, double.NaN, double.NaN, utc, true, x, y, z, Math.Sqrt(x * x + y * y + z * z))
        {
            Source = PlayerPositionSource.Screen,
        };
        lock (_lock)
        {
            if (_history.Count == 0 || Distance(_history[^1], position) >= IPlayerPositionService.ScreenHistoryStep)
            {
                _history.Add(position);
            }
            Last = position;
        }
        PositionReceived?.Invoke(this, position);
    }

    private static double Distance(PlayerPosition a, PlayerPosition b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    protected void RejectCopy(string reason) => CopyRejected?.Invoke(this, reason);

    protected void OnListeningChanged() => ListeningChanged?.Invoke(this, EventArgs.Empty);

    public virtual void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}

/// <summary>Position factice pour le concepteur Avalonia : pas d'écoute du presse-papiers.</summary>
public sealed class DesignPlayerPositionService(INetworkTimeService time) : PlayerPositionServiceBase(time)
{
    public override bool IsListening => false;

    public override bool StartListening(out string? error)
    {
        error = null;
        return true;
    }

    public override void StopListening()
    {
    }
}
