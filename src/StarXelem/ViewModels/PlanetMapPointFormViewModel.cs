using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;

namespace StarXelem.ViewModels;

/// <summary>Icône ou couleur proposée par le formulaire d'un point.</summary>
public sealed partial class PlanetPointChoice : ObservableObject
{
    private readonly Action<PlanetPointChoice> _select;

    public PlanetPointChoice(string key, string label, IBrush? brush, Action<PlanetPointChoice> select)
    {
        Key = key;
        Label = label;
        Brush = brush;
        _select = select;
    }

    public string Key { get; }

    public string Label { get; }

    /// <summary>Pastille d'une couleur ; null pour une icône.</summary>
    public IBrush? Brush { get; }

    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Select() => _select(this);
}

/// <summary>Formulaire d'un point, nouveau ou à modifier.</summary>
public sealed partial class PlanetMapPointFormViewModel : ObservableObject
{
    private readonly PlanetUserPoint _original;
    private readonly string _defaultName;
    private readonly double _radius;

    /// <summary>Serveur proposé par la case : celui du point, sinon celui du joueur.</summary>
    private string? _server;
    private string? _currentServer;
    private (double X, double Y, double Z) _at;

    /// <summary>La position du joueur datait de plus de 60 s quand elle a été prise : la prochaine lecture la remplace.</summary>
    private bool _isPlayerPositionOld;
    private bool _isAtPlayer;

    private PlanetMapPointFormViewModel(PlanetUserPoint original, bool isNew, string? currentServer, double radius)
    {
        _original = original;
        _defaultName = original.Name;
        _radius = radius;
        _currentServer = currentServer;
        _server = original.Server ?? currentServer;
        _useServer = original.Server is not null;
        _at = (original.X, original.Y, original.Z);
        _name = original.Name;
        _note = original.Note;
        IsNew = isNew;
        Icons = PlanetUserPointLook.Icons.Select(i => new PlanetPointChoice(i.Key, i.Label, null, SelectIcon) { IsSelected = i.Key == original.Icon }).ToList();
        Colors = PlanetUserPointLook.Colors.Select(c => new PlanetPointChoice(c.Key, c.Label, PlanetPointItem.BrushOf(c), SelectColor) { IsSelected = c.Key == original.Color }).ToList();
        PositionText = PlanetMapFormat.Position(original.X, original.Y, original.Z);
    }

    /// <summary>Nouveau point ; sa position est donnée ensuite par <see cref="PlaceAtPlayer"/> ou <see cref="PlaceOnMap"/>.</summary>
    public static PlanetMapPointFormViewModel ForNew(string name, string? currentServer, double radius) =>
        new(new PlanetUserPoint(Guid.NewGuid(), name, PlanetUserPointLook.DefaultIcon.Key, PlanetUserPointLook.DefaultColor.Key, "", null, radius, 0, 0, DateTime.UtcNow),
            true, currentServer, radius);

    public static PlanetMapPointFormViewModel ForEdit(PlanetUserPoint point, string? currentServer, double radius) => new(point, false, currentServer, radius);

    public Guid PointId => _original.Id;

    public bool IsNew { get; }

    public bool IsEdit => !IsNew;

    public string Caption => IsNew ? "Nouveau point" : "Mon point";

    public string Title => IsNew ? "Ajouter un point" : "Modifier";

    public int MaxNameLength => PlanetUserPoint.MaxNameLength;

    public int MaxNoteLength => PlanetUserPoint.MaxNoteLength;

    public IReadOnlyList<PlanetPointChoice> Icons { get; }

    public IReadOnlyList<PlanetPointChoice> Colors { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Draft))]
    private string _name;

    [ObservableProperty]
    private string _note;

    /// <summary>La position a été choisie sur la carte : un autre clic la déplace.</summary>
    public bool IsOnMap { get; private set; }

    /// <summary>Le joueur a une position connue : « Déplacer à ma position » est possible.</summary>
    [ObservableProperty]
    private bool _canMoveToPlayer;

    /// <summary>Échec de l'enregistrement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    public bool HasError => Error.Length > 0;

    /// <summary>Point tel qu'il serait enregistré maintenant ; la carte le dessine en pointillé.</summary>
    public PlanetUserPoint Draft
    {
        get
        {
            var name = PlanetUserPointCodec.CleanName(Name);
            return _original with
            {
                Name = name.Length > 0 ? name : _defaultName, Note = PlanetUserPointCodec.CleanNote(Note), Icon = Icons.First(i => i.IsSelected).Key,
                Color = Colors.First(c => c.IsSelected).Key, Server = UseServer ? _server : null, X = _at.X, Y = _at.Y, Z = _at.Z,
            };
        }
    }

    private void SelectIcon(PlanetPointChoice choice) => SelectOnly(Icons, choice);

    private void SelectColor(PlanetPointChoice choice) => SelectOnly(Colors, choice);

    private void SelectOnly(IReadOnlyList<PlanetPointChoice> choices, PlanetPointChoice selected)
    {
        foreach (var choice in choices)
        {
            choice.IsSelected = choice == selected;
        }
        OnPropertyChanged(nameof(Draft));
    }

    // ------------------------------------------------------------------ serveur

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerName), nameof(ServerId), nameof(CanReplaceServer))]
    private bool _useServer;

    private bool HasOriginalServer => _original.Server is not null;

    public string ServerLabel => HasOriginalServer ? "Associer un serveur" : "Ajouter le serveur actuel";

    public bool CanUseServer => _server is not null;

    public string ServerName => _server is null ? "Vous n'êtes pas en jeu." : HasOriginalServer && !UseServer ? "Aucun serveur" : PlanetServer.Parse(_server).Name;

    /// <summary>Identifiant complet, affiché après le nom court.</summary>
    public string ServerId => _server is null || HasOriginalServer && !UseServer ? "" : _server;

    /// <summary>Le point a un serveur, et le joueur est sur un autre.</summary>
    public bool CanReplaceServer => HasOriginalServer && UseServer && _currentServer is not null && _currentServer != _server;

    public string ReplaceServerLabel => _currentServer is null ? "" : $"Remplacer par le serveur actuel ({PlanetServer.Parse(_currentServer).Name})";

    [RelayCommand]
    private void ReplaceServer()
    {
        _server = _currentServer ?? _server;
        NotifyServer();
    }

    /// <summary>Le joueur a changé de serveur ou a quitté le jeu. Un serveur déjà coché est gardé.</summary>
    public void SetCurrentServer(string? server)
    {
        _currentServer = server;
        if (!HasOriginalServer && !UseServer)
        {
            _server = server;
        }
        NotifyServer();
    }

    private void NotifyServer()
    {
        OnPropertyChanged(nameof(CanUseServer));
        OnPropertyChanged(nameof(ServerName));
        OnPropertyChanged(nameof(ServerId));
        OnPropertyChanged(nameof(CanReplaceServer));
        OnPropertyChanged(nameof(ReplaceServerLabel));
    }

    // ------------------------------------------------------------------ position

    /// <summary>D'où vient la position du point.</summary>
    [ObservableProperty]
    private string _positionText = "";

    /// <summary>Raison de se méfier de la position, ou vide.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPositionWarning))]
    private string _positionWarning = "";

    public bool HasPositionWarning => PositionWarning.Length > 0;

    /// <summary>Le point existant a été déplacé à la position du joueur.</summary>
    [ObservableProperty]
    private bool _isMoved;

    /// <summary>Place le point à la position du joueur.</summary>
    /// <param name="age">Âge de la position.</param>
    public void PlaceAtPlayer(PlayerPosition player, TimeSpan age)
    {
        IsOnMap = false;
        _isAtPlayer = true;
        _isPlayerPositionOld = age > PlayerPosition.OldAfter;
        _at = (player.X, player.Y, player.Z);
        IsMoved = IsEdit;
        var altitude = $"Altitude {PlanetMapFormat.Integer(Math.Round(player.DistanceToCenter - _radius))} m.";
        PositionText = IsEdit
            ? $"Déplacé à votre position, à {PlanetMapFormat.Distance(PlanetMath.Distance(_original.X, _original.Y, _original.Z, player.X, player.Y, player.Z))} de l'ancienne. "
              + "Enregistrez pour valider."
            : player.Source == PlayerPositionSource.Screen ? $"Votre position, lue à l'écran il y a {PlanetMapFormat.Age(age)}.\n{altitude}"
            : $"Votre position d'il y a {PlanetMapFormat.Age(age)}.\n{altitude}";
        var warnings = new List<string>();
        if (_isPlayerPositionOld)
        {
            warnings.Add($"Position d'il y a {PlanetMapFormat.Age(age)}. Si vous avez bougé depuis, le point sera au mauvais endroit : refaites un relevé.");
        }
        if (player is { Source: PlayerPositionSource.ShowLocation, ClockSynchronized: false })
        {
            warnings.Add("Heure réseau indisponible. L'horloge du PC peut décaler le point de plusieurs centaines de mètres. La lecture écran n'a pas ce défaut.");
        }
        PositionWarning = string.Join("\n", warnings);
        OnPropertyChanged(nameof(Draft));
    }

    /// <summary>
    /// Nouvelle position du joueur pendant la saisie. Le point reste où il a été pris, sauf si l'ancienne position était trop vieille ou si le joueur vient
    /// de refaire un relevé.
    /// </summary>
    public void OnPlayerMoved(PlayerPosition player, TimeSpan age)
    {
        if (_isAtPlayer && (_isPlayerPositionOld || player.Source == PlayerPositionSource.ShowLocation))
        {
            PlaceAtPlayer(player, age);
        }
    }

    /// <summary>Place le point à un endroit choisi sur la carte.</summary>
    /// <param name="altitude">Altitude du sol, en mètres.</param>
    /// <param name="precision">Taille d'un pixel de la carte, en mètres.</param>
    public void PlaceOnMap(UnitVector direction, double altitude, double precision)
    {
        IsOnMap = true;
        _isAtPlayer = false;
        var r = _radius + altitude;
        _at = (r * direction.X, r * direction.Y, r * direction.Z);
        PositionWarning = "";
        PositionText = $"Choisi sur la carte · précision {PrecisionText(precision)} à ce zoom.\nAltitude {PlanetMapFormat.Integer(Math.Round(altitude))} m, d'après le relief. "
                       + "Cliquez ailleurs pour le déplacer, ou zoomez pour être plus précis.";
        OnPropertyChanged(nameof(Draft));
    }

    /// <summary>« ± 43 m » : un pixel de la carte, un mètre au moins.</summary>
    public static string PrecisionText(double metersPerPixel) => $"± {PlanetMapFormat.Distance(Math.Max(1, Math.Ceiling(metersPerPixel)))}";
}
