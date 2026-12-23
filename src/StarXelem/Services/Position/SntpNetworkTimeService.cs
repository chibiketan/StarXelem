using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Position;

/// <summary>
/// Mesure l'écart de l'horloge du PC par SNTP (UDP 123) : <c>time.windows.com</c>, puis <c>pool.ntp.org</c> en secours. Quatre requêtes par
/// serveur ; on garde celle dont l'aller-retour est le plus court. La requête ne transmet aucune donnée (48 octets, en-tête client seul).
/// </summary>
/// <remarks>Portage du calage de <c>releve_showlocation.py</c>.</remarks>
public sealed class SntpNetworkTimeService : INetworkTimeService
{
    /// <summary>Serveurs interrogés, dans l'ordre.</summary>
    public static readonly string[] Servers = ["time.windows.com", "pool.ntp.org"];

    /// <summary>Intervalle entre deux mesures.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(30);

    private const int Attempts = 4;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private static readonly DateTime NtpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ILogger<SntpNetworkTimeService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;

    public SntpNetworkTimeService(ILogger<SntpNetworkTimeService> logger)
    {
        _logger = logger;
    }

    public TimeSpan? Offset { get; private set; }

    public string? Server { get; private set; }

    public TimeSpan? RoundTrip { get; private set; }

    public DateTime? LastSyncUtc { get; private set; }

    public event EventHandler? StatusChanged;

    public void Start()
    {
        _timer ??= new Timer(_ => _ = SyncAsync(), null, TimeSpan.Zero, Period);
    }

    public async Task<bool> SyncAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            foreach (var server in Servers)
            {
                (TimeSpan Offset, TimeSpan RoundTrip)? best = null;
                for (var i = 0; i < Attempts; i++)
                {
                    try
                    {
                        var r = await QueryAsync(server, cancellationToken);
                        if (best is null || r.RoundTrip < best.Value.RoundTrip)
                        {
                            best = r;
                        }
                    }
                    catch (Exception ex) when (ex is SocketException or TimeoutException or OperationCanceledException or InvalidDataException
                                                   && !cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogDebug(ex, "SNTP : pas de réponse de {Server}", server);
                    }
                }
                if (best is { } b)
                {
                    Offset = b.Offset;
                    RoundTrip = b.RoundTrip;
                    Server = server;
                    LastSyncUtc = DateTime.UtcNow;
                    _logger.LogInformation("SNTP {Server} : horloge du PC décalée de {Offset:F3} s (aller-retour {Rtt:F0} ms)", server,
                        -b.Offset.TotalSeconds, b.RoundTrip.TotalMilliseconds);
                    return true;
                }
            }
            _logger.LogWarning("SNTP : aucun serveur de temps ne répond ; l'horloge du PC sert telle quelle.");
            return false;
        }
        finally
        {
            _gate.Release();
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static async Task<(TimeSpan Offset, TimeSpan RoundTrip)> QueryAsync(string server, CancellationToken cancellationToken)
    {
        using var udp = new UdpClient();
        udp.Connect(server, 123);
        var request = new byte[48];
        request[0] = 0x23; // LI = 0, version 4, mode 3 (client)
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(Timeout);
        var sent = DateTime.UtcNow;
        var clock = Stopwatch.StartNew();
        await udp.SendAsync(request, cts.Token);
        var reply = await udp.ReceiveAsync(cts.Token);
        var received = sent + clock.Elapsed;
        return ComputeOffset(reply.Buffer, sent, received);
    }

    /// <summary>
    /// Écart et aller-retour d'une réponse SNTP : écart = ((t1 − t0) + (t2 − t3)) / 2, aller-retour = (t3 − t0) − (t2 − t1), avec t0 et t3
    /// les heures d'envoi et de réception du PC, t1 et t2 celles de réception et d'émission du serveur.
    /// </summary>
    /// <exception cref="InvalidDataException">Réponse trop courte, ou serveur non synchronisé (strate 0).</exception>
    public static (TimeSpan Offset, TimeSpan RoundTrip) ComputeOffset(ReadOnlySpan<byte> reply, DateTime sentUtc, DateTime receivedUtc)
    {
        if (reply.Length < 48 || reply[1] == 0)
        {
            throw new InvalidDataException("Réponse SNTP invalide");
        }
        var t1 = ReadTimestamp(reply[32..]);
        var t2 = ReadTimestamp(reply[40..]);
        var offset = ((t1 - sentUtc) + (t2 - receivedUtc)) / 2;
        var roundTrip = (receivedUtc - sentUtc) - (t2 - t1);
        return (offset, roundTrip);
    }

    /// <summary>Horodatage NTP (secondes depuis 1900 et fraction sur 2³², gros-boutiste).</summary>
    public static DateTime ReadTimestamp(ReadOnlySpan<byte> b)
    {
        var seconds = BinaryPrimitives.ReadUInt32BigEndian(b);
        var fraction = BinaryPrimitives.ReadUInt32BigEndian(b[4..]);
        return NtpEpoch.AddTicks(seconds * TimeSpan.TicksPerSecond + (long)(fraction * (double)TimeSpan.TicksPerSecond / 4294967296.0));
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _gate.Dispose();
    }
}
