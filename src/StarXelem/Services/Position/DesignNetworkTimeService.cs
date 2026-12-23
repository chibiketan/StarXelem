namespace StarXelem.Services.Position;

/// <summary>Heure réseau factice pour le concepteur Avalonia : horloge du PC en avance de 0,438 s, sans requête.</summary>
public sealed class DesignNetworkTimeService : INetworkTimeService
{
    public TimeSpan? Offset { get; } = TimeSpan.FromMilliseconds(-438);

    public string? Server => "time.windows.com";

    public TimeSpan? RoundTrip { get; } = TimeSpan.FromMilliseconds(24);

    public DateTime? LastSyncUtc { get; } = DateTime.UtcNow;

#pragma warning disable CS0067 // jamais levé en mode design
    public event EventHandler? StatusChanged;
#pragma warning restore CS0067

    public void Start()
    {
    }

    public Task<bool> SyncAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

    public void Dispose()
    {
    }
}
