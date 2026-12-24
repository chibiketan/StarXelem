using System.Globalization;
using StarXelem.Services.Planet.Map;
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
public sealed record PlanetOverlayState(
    PlanetOverlayKind Kind, string TabValue, string TabUnit, string Name, double? TargetHeading, double? VehicleHeading, double? Turn,
    string TurnText, string ElevationText, string Note, bool IsEstimated = false, string TravelledText = "")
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
        PositionEstimate? estimate = null, ScreenReadInfo? screen = null)
    {
        if (target is null)
        {
            return new PlanetOverlayState(PlanetOverlayKind.NoTarget, "Aucune cible", "", "", null, null, null, "", "",
                "Choisissez un amas ou un lieu sur la carte de Nyx I, puis « Cibler ».");
        }
        if (player is null)
        {
            return new PlanetOverlayState(PlanetOverlayKind.Waiting, "En attente", "", target.Name, null, null, null, "", "",
                screen is not null ? ScreenHint(screen.Status)
                : isListening ? "Tapez /showlocation dans le chat, puis copiez la réponse."
                : "Écoute de /showlocation arrêtée : relancez-la depuis la carte.");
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
        var distance = PlanetMapGeo.Distance(x, y, z, target.X, target.Y, target.Z);
        var (value, unit) = FormatDistance(distance, isEstimated);
        var cap = PlanetMapGeo.Heading(x, y, z, target.X, target.Y, target.Z);
        double? turn = vehicleHeading is { } h ? TurnAngle(h, cap) : null;
        var dz = Math.Round(Math.Sqrt(target.X * target.X + target.Y * target.Y + target.Z * target.Z) - Math.Sqrt(x * x + y * y + z * z));
        var isInterrupted = !isFresh && estimate is { Stop: not EstimateStop.None };
        var isOld = isInterrupted || estimate is null && (age > PlayerPosition.OldAfter || isScreen && screen?.Status == ScreenReadStatus.Unreadable);
        var askAgain = screen is not null ? ScreenHint(screen.Status) : isListening ? "refaites /showlocation" : "écoute arrêtée, relancez-la depuis la carte";
        string note;
        if (isFresh)
        {
            note = "Position lue à l'écran";
            note += vehicleHeading is null ? " · sans télémétrie" : "";
        }
        else if (isInterrupted)
        {
            note = $"Estimation interrompue ({StopLabel(estimate!.Stop)}) : {askAgain}";
        }
        else if (estimate is not null)
        {
            note = $"{(isScreen ? "Position lue" : "Relevé")} il y a {FormatAge(age)}";
            if (isScreen && screen is { Status: not ScreenReadStatus.Reading })
            {
                note += $" · {askAgain}";
            }
            else if (isEstimated && distance < estimate.Travelled * RemainingShare)
            {
                note += $" · cible proche : {askAgain}";
            }
        }
        else
        {
            note = $"Position d'il y a {FormatAge(age)}";
            note += isOld ? $" : {askAgain}" : vehicleHeading is null ? " · sans télémétrie" : "";
        }
        if (!player.ClockSynchronized)
        {
            note += " · heure du PC (NTP indisponible)";
        }
        var travelled = "";
        if (estimate is not null && !isFresh)
        {
            var (length, lengthUnit) = FormatDistance(estimate.Travelled, true);
            travelled = $"{length} {lengthUnit}";
        }
        return new PlanetOverlayState(isOld ? PlanetOverlayKind.OldPosition : PlanetOverlayKind.Guiding, value, unit, target.Name, cap, vehicleHeading, turn,
            turn is { } t ? TurnLabel(t) : "",
            $"{(dz >= 0 ? "+" : "−")}{Math.Abs(dz).ToString("N0", CultureInfo.CurrentCulture)} m", note, isEstimated, travelled);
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

    /// <summary>Angle à tourner pour passer du cap <paramref name="from"/> au cap <paramref name="to"/>, de −180 à 180° (positif vers la droite).</summary>
    public static double TurnAngle(double from, double to) => ((to - from) % 360 + 540) % 360 - 180;

    private static bool IsAheadAt(double turn) => Math.Abs(turn) <= AheadDegrees;

    private static string TurnLabel(double turn) => IsAheadAt(turn)
        ? "Droit devant"
        : $"Tourner de {Math.Round(Math.Abs(turn)):0}° à {(turn > 0 ? "droite" : "gauche")}";

    /// <summary>Cap affiché, de 0 à 359°.</summary>
    public static string FormatHeading(double? heading) => heading is { } h ? $"{Math.Round(h) % 360:0}°" : "";

    private static (string Value, string Unit) FormatDistance(double d, bool isEstimated) => d >= 1000
        ? ((d / 1000).ToString(d >= 100_000 ? "N0" : isEstimated ? "N1" : "N2", CultureInfo.CurrentCulture), "km")
        : (d.ToString("N0", CultureInfo.CurrentCulture), "m");

    private static string FormatAge(TimeSpan age) => age.TotalSeconds < 60 ? $"{age.TotalSeconds:0} s"
        : age.TotalMinutes < 60 ? $"{Math.Floor(age.TotalMinutes):0} min"
        : $"{Math.Floor(age.TotalHours):0} h {age.Minutes:00}";
}
