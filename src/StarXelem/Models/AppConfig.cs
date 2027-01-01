using System.Globalization;

namespace StarXelem.Models;

/// <summary>
/// Configuration CLI statique : --screen, --screenshot, --close, --load-items, --items-report, --select-item, --load-ships, --ships-report, --open-loadout, --offline, --clear-cache, --rebuild-db, --load-friends, --load-reputations, --grpc-trace
/// </summary>
static class AppConfig
{
    public static string? ScreenName { get; set; }
    public static string? ScreenshotPath { get; set; }
    /// <summary>Écran carte : vue « latitude,longitude,largeur en km » à afficher avant la capture (point décimal).</summary>
    public static MapViewOption? MapView { get; set; }
    /// <summary>Écran carte : minerais à cocher avant la capture (clés séparées par des virgules, ex. « savrilium,torite »).</summary>
    public static IReadOnlySet<string> MapLayers { get; set; } = new HashSet<string>();
    /// <summary>
    /// Écran carte : calque « Terrain » à afficher avant la capture : un fond (<c>eco</c>, <c>geo</c>, <c>soil</c>), des étiquettes (<c>rock</c>, <c>field</c>,
    /// <c>stagnant</c>, <c>dry</c>) et <c>open</c> pour ouvrir le panneau, séparés par des virgules.
    /// </summary>
    public static IReadOnlySet<string> MapTerrain { get; set; } = new HashSet<string>();
    /// <summary>Écran carte : ouvre la fiche de l'amas affiché le plus proche du centre de la vue avant la capture.</summary>
    public static bool MapSelect { get; set; }
    /// <summary>Écran carte : base des rochers à utiliser à la place de %LOCALAPPDATA%\StarXelem\planets.db (essais, captures).</summary>
    public static string? MapDatabasePath { get; set; }
    /// <summary>Écran carte : position du joueur simulée « latitude,longitude,altitude en m,âge en s » (essais, captures).</summary>
    public static MapPlayerOption? MapPlayer { get; set; }
    /// <summary>Écran carte : fichier des points personnalisés à utiliser à la place de %LOCALAPPDATA%\StarXelem\map-points.json (essais, captures).</summary>
    public static string? MapPointsPath { get; set; }
    /// <summary>Écran carte : serveur du joueur simulé, par exemple <c>pub_euw1b_13459838_130</c> (essais, captures).</summary>
    public static string? MapServer { get; set; }
    /// <summary>
    /// Écran carte : états des points personnalisés à montrer, séparés par des virgules : <c>add</c>, <c>list</c>, <c>layers</c>, <c>place</c>, <c>form-me</c>,
    /// <c>form-map</c>, <c>import</c>, ou <c>card</c>, <c>edit</c>, <c>delete</c> pour le premier point de la liste. Avec <c>--screenshot carte.png</c>, chaque état est
    /// aussi capturé à part, dans <c>carte-add.png</c>, etc.
    /// </summary>
    public static IReadOnlyList<string> MapPointsScenes { get; set; } = [];
    /// <summary>Overlay de la carte : cap du vaisseau simulé, à la place de la télémétrie du jeu (essais, captures).</summary>
    public static double? MapHeading { get; set; }
    /// <summary>Overlay de la carte : vitesse simulée en m/s, avec <c>--map-heading</c> (essais, captures).</summary>
    public static double? MapSpeed { get; set; }
    /// <summary>Écran carte : cible la sélection de <c>--map-select</c> et ouvre l'overlay avant la capture.</summary>
    public static bool MapOverlay { get; set; }

    /// <summary><c>--map-read-screen</c> : lit la position à l'écran pour cette session, sans changer le réglage enregistré.</summary>
    public static bool MapReadScreen { get; set; }
    public static bool AutoClose { get; set; }
    /// <summary>Lance un vrai chargement de l'écran Objets, comme un clic sur Charger.</summary>
    public static bool LoadItems { get; set; }
    /// <summary>Fichier JSON où écrire le détail des objets une fois le chargement terminé.</summary>
    public static string? ItemsReportPath { get; set; }
    /// <summary>
    /// Sélectionne le premier objet dont le nom technique contient ce texte : après le chargement si <c>--load-items</c> est donné, sinon parmi
    /// les objets relus du cache au démarrage.
    /// </summary>
    public static string? SelectItem { get; set; }
    /// <summary>Lance un vrai chargement de Mon hangar, comme un clic sur Actualiser.</summary>
    public static bool LoadShips { get; set; }
    /// <summary>Fichier JSON où écrire le détail des vaisseaux une fois le chargement terminé.</summary>
    public static string? ShipsReportPath { get; set; }
    /// <summary>
    /// Ouvre la fiche loadout du premier vaisseau dont le nom contient ce texte : après le chargement si <c>--load-ships</c> est donné, sinon
    /// parmi les vaisseaux relus du cache au démarrage.
    /// </summary>
    public static string? OpenLoadoutShip { get; set; }
    /// <summary>Ne se connecte pas au jeu : les écrans n'affichent que les données relues du cache.</summary>
    public static bool Offline { get; set; }
    /// <summary>Exécute le bouton « Vider le cache » des paramètres, une fois les données enregistrées relues.</summary>
    public static bool ClearCache { get; set; }
    /// <summary>Exécute le bouton « Reconstruire la base » des paramètres, une fois le P4K et la base prêts.</summary>
    public static bool RebuildDatabase { get; set; }
    /// <summary>Lance un vrai chargement de la liste d'amis, comme un clic sur Actualiser.</summary>
    public static bool LoadFriends { get; set; }
    /// <summary>Recharge les réputations une fois le P4K et la base prêts, comme un clic sur Charger les données.</summary>
    public static bool LoadReputations { get; set; }
    /// <summary>Dossier où écrire chaque requête gRPC et sa réponse ; aucune trace n'est écrite si absent.</summary>
    public static string? GrpcTracePath { get; set; }

    public static void Parse(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (arg == "--screen" && i + 1 < args.Length)
            {
                ScreenName = args[++i].ToLowerInvariant();
            }
            else if (arg == "--map-view" && i + 1 < args.Length)
            {
                MapView = Numbers(args[++i], 3) is { } v ? new MapViewOption(v[0], v[1], v[2]) : null;
            }
            else if (arg == "--map-layers" && i + 1 < args.Length)
            {
                MapLayers = args[++i].Split(',', StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            else if (arg == "--map-terrain" && i + 1 < args.Length)
            {
                MapTerrain = args[++i].Split(',', StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            else if (arg == "--map-player" && i + 1 < args.Length)
            {
                MapPlayer = Numbers(args[++i], 4) is { } v ? new MapPlayerOption(v[0], v[1], v[2], v[3]) : null;
            }
            else if (arg == "--map-heading" && i + 1 < args.Length && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var mapHeading))
            {
                MapHeading = mapHeading;
                i++;
            }
            else if (arg == "--map-speed" && i + 1 < args.Length && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var mapSpeed))
            {
                MapSpeed = mapSpeed;
                i++;
            }
            else if (arg == "--map-overlay")
            {
                MapOverlay = true;
            }
            else if (arg == "--map-read-screen")
            {
                MapReadScreen = true;
            }
            else if (arg == "--map-select")
            {
                MapSelect = true;
            }
            else if (arg == "--map-db" && i + 1 < args.Length)
            {
                MapDatabasePath = Path.GetFullPath(args[++i]);
            }
            else if (arg == "--map-points" && i + 1 < args.Length)
            {
                MapPointsPath = Path.GetFullPath(args[++i]);
            }
            else if (arg == "--map-server" && i + 1 < args.Length)
            {
                MapServer = args[++i];
            }
            else if (arg == "--map-points-scenes" && i + 1 < args.Length)
            {
                MapPointsScenes = args[++i].ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
            }
            else if (arg == "--screenshot" && i + 1 < args.Length)
            {
                ScreenshotPath = Path.GetFullPath(args[++i]);
            }
            else if (arg == "--load-items")
            {
                LoadItems = true;
            }
            else if (arg == "--items-report" && i + 1 < args.Length)
            {
                ItemsReportPath = Path.GetFullPath(args[++i]);
                LoadItems = true;
            }
            else if (arg == "--select-item" && i + 1 < args.Length)
            {
                SelectItem = args[++i];
            }
            else if (arg == "--load-ships")
            {
                LoadShips = true;
            }
            else if (arg == "--ships-report" && i + 1 < args.Length)
            {
                ShipsReportPath = Path.GetFullPath(args[++i]);
                LoadShips = true;
            }
            else if (arg == "--open-loadout" && i + 1 < args.Length)
            {
                OpenLoadoutShip = args[++i];
            }
            else if (arg == "--offline")
            {
                Offline = true;
            }
            else if (arg == "--clear-cache")
            {
                ClearCache = true;
            }
            else if (arg == "--rebuild-db")
            {
                RebuildDatabase = true;
            }
            else if (arg == "--load-friends")
            {
                LoadFriends = true;
            }
            else if (arg == "--load-reputations")
            {
                LoadReputations = true;
            }
            else if (arg == "--grpc-trace" && i + 1 < args.Length)
            {
                GrpcTracePath = Path.GetFullPath(args[++i]);
            }
            else if (arg == "--close")
            {
                AutoClose = true;
            }
        }
    }

    /// <summary>Nombres séparés par des virgules (point décimal), ou <c>null</c> s'il n'y en a pas exactement <paramref name="count"/>.</summary>
    private static double[]? Numbers(string text, int count)
    {
        var parts = text.Split(',');
        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
            {
                return null;
            }
        }
        return values.Length == count ? values : null;
    }
}
