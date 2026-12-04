namespace StarXelem.Constants;

/// <summary>
/// Constantes utilisées par la fonctionnalité de scan de signature radar (capture d'écran + lecture du badge + overlay).
/// </summary>
public static class ScanConstants
{
    /// <summary>Taille de cluster pour le minage vaisseau/surface (signature unique par minéral).</summary>
    public const int MinClusterSize = 1;
    public const int MaxClusterSize = 10;

    /// <summary>Taille de cluster pour le minage à la main (FPS) et au véhicule terrestre (GroundVehicle),
    /// où la signature est générique par catégorie et non unique par minéral.</summary>
    public const int MinLargeClusterSize = 20;
    public const int MaxLargeClusterSize = 30;

    /// <summary>Tolérance absolue admise entre la valeur lue et la signature en base (à ajuster après validation en jeu).</summary>
    public const int SignatureTolerance = 0;

    public const int OverlayDurationMs = 5000;

    /// <summary>Nombre de voisins en base proposés quand la signature lue est inconnue.</summary>
    public const int UnknownSignatureNeighbours = 2;

    public const string SettingHotkeyEnabled = "ScanHotkeyEnabled";
    public const string SettingHotkeyKey = "ScanHotkeyKey";
    public const string SettingHotkeyModifiers = "ScanHotkeyModifiers";
    public const string SettingTriggerKind = "ScanTriggerKind";
    public const string SettingJoystickInstanceGuid = "ScanJoystickInstanceGuid";
    public const string SettingJoystickProductName = "ScanJoystickProductName";
    public const string SettingJoystickButton = "ScanJoystickButton";

    /// <summary>Période de lecture de l'état du joystick (DirectInput) sur le thread de déclenchement.</summary>
    public const int JoystickPollIntervalMs = 50;
    /// <summary>Période de ré-énumération des joysticks tant que l'appareil configuré n'est pas branché.</summary>
    public const int JoystickReenumerateIntervalMs = 5000;
    /// <summary>Anti-rebond entre deux déclenchements par bouton de joystick.</summary>
    public const int JoystickDebounceMs = 150;

    public const string DefaultHotkeyKey = "F9";
    public const string DefaultHotkeyModifiers = "Control";

    public const string StarCitizenProcessName = "StarCitizen";

    /// <summary>Variable d'environnement : si définie, les images intermédiaires (capture, pré-traitement) sont écrites dans ce dossier.</summary>
    public const string DebugDirEnvVar = "STARXELEM_SCAN_DEBUG_DIR";

    // --- Détecteur de badge (épingle du HUD), voir Documents/Plans/2026-12-04-scan-lecteur-police-jeu.md ---

    /// <summary>Icône vectorielle de l'épingle dans le Data.p4k : gabarit du détecteur, lue à l'ouverture du fichier.</summary>
    public const string PinIconP4kPath = @"Data\UI\Textures\Vector\MobiGlas\Icons\PU_mobiapp_icon_current_location.svg";

    /// <summary>Hauteur de travail maximale du détecteur : une capture plus haute est d'abord réduite (moyenne de surface).</summary>
    public const int DetectorWorkHeight = 1080;
    /// <summary>Hauteur (px) du gabarit d'épingle : l'image est mise à l'échelle pour que l'épingle cherchée ait cette taille. 12 px : 22/22 ; 9 px : 21/22.</summary>
    public const double DetectorTemplatePinHeight = 12;
    /// <summary>
    /// Hauteurs d'épingle essayées, en fraction de la hauteur de la capture. Mesurée ≈ 0,0105 (22,7 px en 4K) ; la plage
    /// suppose un HUD proportionnel à la résolution. Une plage plus large (0,0055–0,018) garde 22/22 dans le top 5 mais
    /// perd 3 à 4 captures au rang 1.
    /// </summary>
    public static readonly IReadOnlyList<double> DetectorPinHeightFractions = [0.0075, 0.009, 0.0105, 0.012, 0.014];
    /// <summary>Écart-type local minimal (luminance 0–255) sous le gabarit : en dessous, la zone est unie et la corrélation vaut 0.</summary>
    public const double DetectorMinStdDev = 8;
    /// <summary>Nombre de meilleures positions examinées par échelle avant la suppression des non-maxima.</summary>
    public const int DetectorPeakPool = 2000;
    /// <summary>Nombre de candidats retenus par échelle, puis au total après fusion des doublons.</summary>
    public const int DetectorCandidates = 5;
    /// <summary>Poids du bonus de texte : score = corrélation + poids × ln((énergie texte + 1) / (énergie témoin + 1)).</summary>
    public const double DetectorTextBonusWeight = 0.1;
    /// <summary>Bande de texte attendue à droite de l'épingle, en hauteurs d'épingle P depuis son centre : x de +0,6 P à +3 P.</summary>
    public const double DetectorTextBandStart = 0.6;
    public const double DetectorTextBandEnd = 3.0;
    /// <summary>Demi-hauteur de la bande de texte (± 0,3 P autour du centre de l'épingle).</summary>
    public const double DetectorTextBandHalfHeight = 0.3;
    /// <summary>Bandes témoins au-dessus et au-dessous du badge : de 0,75 P à 1,3 P du centre de l'épingle.</summary>
    public const double DetectorControlBandInner = 0.75;
    public const double DetectorControlBandOuter = 1.3;
}
