using StarXelem.Services.Planet;

namespace StarXelem.Services.Position;

/// <summary>D'où vient une position.</summary>
public enum PlayerPositionSource
{
    /// <summary>Copie de <c>/showlocation</c>.</summary>
    ShowLocation,

    /// <summary>Texte de <c>r_DisplayInfo</c> lu à l'écran.</summary>
    Screen,
}

/// <summary>Position du joueur, lue dans une copie <c>/showlocation</c> ou à l'écran.</summary>
/// <param name="RootX">Position dans le repère <c>Root</c> du système, en mètres (texte copié) ; <c>NaN</c> pour une lecture à l'écran.</param>
/// <param name="Utc">Heure de la copie, corrigée par l'heure réseau quand elle est connue.</param>
/// <param name="ClockSynchronized">Vrai si <paramref name="Utc"/> a été corrigée par SNTP ; sinon l'horloge du PC (300 à 700 m d'erreur par jour de dérive).</param>
/// <param name="X">Position dans le repère de la planète, en mètres (repère <c>nyx1</c>).</param>
/// <param name="DistanceToCenter">Distance au centre de la planète, en mètres.</param>
public sealed record PlayerPosition(
    double RootX, double RootY, double RootZ, DateTime Utc, bool ClockSynchronized,
    double X, double Y, double Z, double DistanceToCenter)
{
    /// <summary>Âge au-delà duquel une position est affichée en Attention.</summary>
    public static readonly TimeSpan OldAfter = TimeSpan.FromSeconds(60);

    public PlayerPositionSource Source { get; init; }

    /// <summary>Latitude, en degrés (convention des CSV : <c>asin(z / |p|)</c>).</summary>
    public double Latitude => Math.Asin(Z / DistanceToCenter) * 180 / Math.PI;

    /// <summary>Longitude, en degrés (<c>atan2(y, x)</c>).</summary>
    public double Longitude => Math.Atan2(Y, X) * 180 / Math.PI;
}

/// <summary>
/// Écoute le presse-papiers et publie la position du joueur à chaque copie <c>/showlocation</c>. L'écoute se met en marche et s'arrête à
/// la demande (bouton de l'écran carte) ; l'historique reste en mémoire, pour la session.
/// </summary>
public interface IPlayerPositionService : IDisposable
{
    /// <summary>Distance maximale au centre de la planète : au-delà, la copie est refusée (le joueur n'est pas près de la planète).</summary>
    const double MaxDistanceToCenter = 1_050_000;

    /// <summary>Repère de la planète ; tant qu'il est nul, les copies sont refusées.</summary>
    PlanetFrame? Frame { get; set; }

    /// <summary>Vrai pendant l'écoute du presse-papiers.</summary>
    bool IsListening { get; }

    /// <summary>Écart minimal, en mètres, entre une position lue à l'écran et la précédente pour entrer dans <see cref="History"/>.</summary>
    const double ScreenHistoryStep = 100;

    /// <summary>
    /// Trajet de la session, de la plus ancienne position à la plus récente : toutes les copies <c>/showlocation</c>, et les positions lues à
    /// l'écran tous les <see cref="ScreenHistoryStep"/> mètres.
    /// </summary>
    IReadOnlyList<PlayerPosition> History { get; }

    /// <summary>Dernière position reçue.</summary>
    PlayerPosition? Last { get; }

    /// <summary>Nouvelle position (levé sur le fil d'écoute).</summary>
    event EventHandler<PlayerPosition>? PositionReceived;

    /// <summary>Copie <c>/showlocation</c> refusée, avec la raison (levé sur le fil d'écoute).</summary>
    event EventHandler<string>? CopyRejected;

    /// <summary>L'écoute a démarré ou s'est arrêtée.</summary>
    event EventHandler? ListeningChanged;

    /// <summary>Met l'écoute en marche ; faux, avec la raison, si Windows la refuse.</summary>
    bool StartListening(out string? error);

    /// <summary>Arrête l'écoute.</summary>
    void StopListening();

    /// <summary>
    /// Traite un texte du presse-papiers reçu à <paramref name="pcUtc"/> (horloge du PC) : renvoie la position publiée, ou <c>null</c> si le
    /// texte n'est pas une copie <c>/showlocation</c> ou s'il est refusé.
    /// </summary>
    PlayerPosition? Process(string? text, DateTime pcUtc);

    /// <summary>Publie une position lue à l'écran, déjà dans le repère de la planète (mètres).</summary>
    void Publish(double x, double y, double z, DateTime pcUtc);
}
