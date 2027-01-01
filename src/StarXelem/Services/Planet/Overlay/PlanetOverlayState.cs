using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;

namespace StarXelem.Services.Planet.Overlay;

public enum PlanetOverlayKind
{
    /// <summary>Aucune cible choisie sur la carte.</summary>
    NoTarget,

    /// <summary>Une cible, mais pas encore de position.</summary>
    Waiting,

    Guiding,

    /// <summary>La dernière position a plus de 60 s sans estimation, ou l'estimation est interrompue.</summary>
    OldPosition,
}

/// <summary>État de la lecture régulière de la position à l'écran.</summary>
public sealed record ScreenReadInfo(TimeSpan Interval, ScreenReadStatus Status)
{
    /// <summary>Retard toléré sur le rythme avant de compter la distance parcourue (choix du 2026-12-23).</summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);

    /// <summary>Une lecture de cet âge vient d'être faite : rien à estimer pour l'utilisateur.</summary>
    public bool IsFresh(TimeSpan age) => age < Interval + Tolerance;
}

/// <summary>Contenu de l'overlay de guidage (forme O1 de la maquette, Documents/2026-12-21-maquettes-carte-nyx1.html, § 4).</summary>
/// <param name="TabValue">Onglet : distance, ou état.</param>
/// <param name="Name">Nom de la cible, vide sans cible.</param>
/// <param name="TargetHeading">Cap de la cible depuis la dernière position, en degrés.</param>
/// <param name="VehicleHeading">Cap du vaisseau, si la télémétrie le donne.</param>
/// <param name="Turn">Angle à tourner, de −180 à 180° (positif vers la droite) ; nul sans cap du vaisseau.</param>
/// <param name="IsEstimated">Distance, cap de la cible et dénivelé estimés avec la vitesse du vaisseau, depuis le dernier relevé.</param>
/// <param name="TravelledText">Distance parcourue depuis le dernier relevé, vide sans estimation ou si l'écran vient d'être lu.</param>
/// <param name="ServerWarning">La cible est un point d'un autre serveur ; vide sinon.</param>
public sealed record PlanetOverlayState(
    PlanetOverlayKind Kind, string TabValue, string TabUnit, string Name, double? TargetHeading, double? VehicleHeading, double? Turn,
    string TurnText, string ElevationText, string Note, bool IsEstimated = false, string TravelledText = "", string ServerWarning = "")
{
    /// <summary>Distance parcourue, en mètres, à partir de laquelle les valeurs sont marquées « estimées ».</summary>
    private const double EstimatedFrom = 1;

    /// <summary>Un nouveau relevé est conseillé quand il reste moins que cette part de la distance parcourue.</summary>
    private const double RemainingShare = 0.1;

    /// <summary>En dessous de cet écart, en degrés, la cible est droit devant.</summary>
    private const double AheadDegrees = 2;

    /// <summary>La cible est droit devant : rien à tourner.</summary>
    public bool IsAhead => Turn is { } turn && IsAheadAt(turn);

    public static PlanetOverlayState Build(PlanetMapTarget? target, PlayerPosition? player, double? vehicleHeading, DateTime utcNow, bool isListening,
        PositionEstimate? estimate = null, ScreenReadInfo? screen = null, string? currentServer = null)
    {
        if (target is null)
        {
            return new PlanetOverlayState(PlanetOverlayKind.NoTarget, "Aucune cible", "", "", null, null, null, "", "",
                "Choisissez un amas, un lieu ou un de vos points sur la carte de Nyx I, puis « Cibler ».");
        }
        var serverWarning = PlanetServer.OverlayWarning(target.UserPoint?.Server, currentServer);
        if (player is null)
        {
            return new PlanetOverlayState(PlanetOverlayKind.Waiting, "En attente", "", target.Name, null, null, null, "", "",
                screen is not null ? ScreenHint(screen.Status)
                : isListening ? "Tapez /showlocation dans le chat, puis copiez la réponse."
                : "Écoute de /showlocation arrêtée : relancez-la depuis la carte.",
                ServerWarning: serverWarning);
        }

        if (estimate is not null && !ReferenceEquals(estimate.Origin, player))
        {
            // un nouveau relevé vient d'arriver, l'estimation n'en part pas encore
            estimate = null;
        }
        var age = utcNow - player.Utc;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }
        var isScreen = player.Source == PlayerPositionSource.Screen;
        // entre deux lectures de l'écran, l'estimation sert à suivre le mouvement, sans être signalée
        var isFresh = isScreen && screen is not null && screen.IsFresh(age);
        var hasMoved = estimate is { Travelled: >= EstimatedFrom };
        var isEstimated = hasMoved && !isFresh;
        var (x, y, z) = hasMoved ? (estimate!.X, estimate.Y, estimate.Z) : (player.X, player.Y, player.Z);
        var distance = PlanetMath.Distance(x, y, z, target.X, target.Y, target.Z);
        var (value, unit) = PlanetMapFormat.DistanceParts(distance, isEstimated);
        var cap = PlanetMapGeo.Heading(x, y, z, target.X, target.Y, target.Z);
        double? turn = vehicleHeading is { } h ? PlanetMapGeo.TurnAngle(h, cap) : null;
        var dz = PlanetMath.Length(target.X, target.Y, target.Z) - PlanetMath.Length(x, y, z);
        var isInterrupted = !isFresh && estimate is { Stop: not EstimateStop.None };
        var isOld = isInterrupted || estimate is null && (age > PlayerPosition.OldAfter || isScreen && screen?.Status == ScreenReadStatus.Unreadable);
        var situation = isFresh ? NoteKind.Fresh : isInterrupted ? NoteKind.Interrupted : estimate is not null ? NoteKind.Estimated : NoteKind.Plain;
        var isNear = isEstimated && distance < estimate!.Travelled * RemainingShare;
        var note = BuildNote(situation, player, age, estimate, screen, isListening, isOld, isNear, hasTelemetry: vehicleHeading is not null);
        var travelled = estimate is not null && !isFresh ? PlanetMapFormat.Distance(estimate.Travelled, isEstimated: true) : "";
        return new PlanetOverlayState(isOld ? PlanetOverlayKind.OldPosition : PlanetOverlayKind.Guiding, value, unit, target.Name, cap, vehicleHeading, turn,
            turn is { } t ? TurnLabel(t) : "",
            PlanetMapFormat.AltitudeGap(dz), note, isEstimated, travelled, serverWarning);
    }

    private enum NoteKind
    {
        /// <summary>L'écran vient d'être lu.</summary>
        Fresh,

        /// <summary>L'estimation s'est arrêtée (sortie du vaisseau, voyage quantique, vitesse non reçue).</summary>
        Interrupted,

        /// <summary>La position suit la vitesse du vaisseau.</summary>
        Estimated,

        /// <summary>Dernier relevé, sans estimation.</summary>
        Plain,
    }

    /// <summary>Ligne du bas : d'où vient la position, son âge, et s'il faut en refaire une.</summary>
    private static string BuildNote(NoteKind kind, PlayerPosition player, TimeSpan age, PositionEstimate? estimate, ScreenReadInfo? screen, bool isListening,
        bool isOld, bool isNear, bool hasTelemetry)
    {
        var isScreen = player.Source == PlayerPositionSource.Screen;
        var askAgain = screen is not null ? ScreenHint(screen.Status) : isListening ? "refaites /showlocation" : "écoute arrêtée, relancez-la depuis la carte";
        var telemetry = hasTelemetry ? "" : " · sans télémétrie";
        var note = kind switch
        {
            NoteKind.Fresh => $"Position lue à l'écran{telemetry}",
            NoteKind.Interrupted => $"Estimation interrompue ({StopLabel(estimate!.Stop)}) : {askAgain}",
            NoteKind.Estimated => $"{(isScreen ? "Position lue" : "Relevé")} il y a {PlanetMapFormat.Age(age)}"
                                  + (isScreen && screen is { Status: not ScreenReadStatus.Reading } ? $" · {askAgain}" : isNear ? $" · cible proche : {askAgain}" : ""),
            _ => $"Position d'il y a {PlanetMapFormat.Age(age)}{(isOld ? $" : {askAgain}" : telemetry)}",
        };
        return player.ClockSynchronized ? note : note + " · heure du PC (NTP indisponible)";
    }

    /// <summary>Ce qu'il faut faire pour que la lecture de l'écran fonctionne.</summary>
    public static string ScreenHint(ScreenReadStatus status) => status switch
    {
        ScreenReadStatus.GameNotFound => "Lecture de l'écran en attente : la fenêtre du jeu est introuvable.",
        ScreenReadStatus.Unreadable => $"Aucune position de Nyx I lue à l'écran : tapez « {IScreenPositionService.GameCommand} » dans la console du jeu et dégagez le coin en haut à droite.",
        _ => "lecture de l'écran en cours",
    };

    private static string StopLabel(EstimateStop stop) => stop switch
    {
        EstimateStop.LeftVehicle => "sortie du vaisseau",
        EstimateStop.QuantumTravel => "voyage quantique",
        _ => "vitesse non reçue",
    };

    private static bool IsAheadAt(double turn) => Math.Abs(turn) <= AheadDegrees;

    private static string TurnLabel(double turn) => IsAheadAt(turn)
        ? "Droit devant"
        : $"Tourner de {Math.Round(Math.Abs(turn)):0}° à {(turn > 0 ? "droite" : "gauche")}";
}
