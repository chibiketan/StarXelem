namespace StarXelem.Services.Position;

/// <summary>
/// Heure vraie, prise sur un serveur de temps (SNTP) : l'horloge du PC peut dériver de 0,5 à 1 s par jour, soit 300 à 700 m de rotation
/// à la surface de Nyx I. L'écart est mesuré au démarrage de l'application, puis toutes les 30 minutes.
/// </summary>
public interface INetworkTimeService : IDisposable
{
    /// <summary>Écart heure vraie − horloge du PC, ou <c>null</c> tant qu'aucun serveur n'a répondu.</summary>
    TimeSpan? Offset { get; }

    /// <summary>Serveur de la dernière mesure réussie.</summary>
    string? Server { get; }

    /// <summary>Aller-retour de la dernière mesure réussie (l'incertitude vaut au plus la moitié).</summary>
    TimeSpan? RoundTrip { get; }

    /// <summary>Heure (UTC, horloge du PC) de la dernière mesure réussie.</summary>
    DateTime? LastSyncUtc { get; }

    /// <summary>Vrai si une mesure a réussi.</summary>
    bool IsSynchronized => Offset is not null;

    /// <summary>Levé après chaque tentative de mesure.</summary>
    event EventHandler? StatusChanged;

    /// <summary>Lance la première mesure et la mesure périodique (sans attendre).</summary>
    void Start();

    /// <summary>Mesure l'écart maintenant ; faux si aucun serveur ne répond (l'écart précédent est gardé).</summary>
    Task<bool> SyncAsync(CancellationToken cancellationToken = default);

    /// <summary>Corrige une heure de l'horloge du PC (UTC) ; sans mesure, la renvoie telle quelle.</summary>
    DateTime Correct(DateTime pcUtc) => Offset is { } o ? pcUtc + o : pcUtc;
}
