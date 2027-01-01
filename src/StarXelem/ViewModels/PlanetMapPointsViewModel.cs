using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;

namespace StarXelem.ViewModels;

/// <summary>
/// Points de l'utilisateur (maquette Documents/2026-12-27-maquettes-points-personnalises-nyx1.html) : menu « Ajouter un point », formulaires, case et liste
/// « Mes points » du menu « Couches ».
/// </summary>
public sealed partial class PlanetMapPointsViewModel : ObservableObject
{
    private readonly IPlanetUserPointStore _store;
    private readonly ICurrentServerService _server;
    private readonly PlanetMapSession _session;
    private readonly IPlayerPositionService _position;
    private readonly INetworkTimeService _ntp;
    private readonly ILogger _logger;
    private double _metersPerPixel = 1;

    public PlanetMapPointsViewModel(IPlanetUserPointStore store, ICurrentServerService server, PlanetMapSession session, IPlayerPositionService position, INetworkTimeService ntp,
        ILogger logger)
    {
        _store = store;
        _server = server;
        _session = session;
        _position = position;
        _ntp = ntp;
        _logger = logger;
        UpdatePosition();
    }

    /// <summary>Un point de la liste a été choisi, ou un point vient d'être collé : la carte se centre dessus.</summary>
    public event EventHandler<PlanetUserPoint>? PointChosen;

    /// <summary>Un point a été créé ou modifié.</summary>
    public event EventHandler<PlanetUserPoint>? PointSaved;

    /// <summary>Un point a été supprimé.</summary>
    public event EventHandler<PlanetUserPoint>? PointDeleted;

    /// <summary>Serveur du joueur, ou null hors du jeu.</summary>
    public string? CurrentServer => _server.Current;

    // ------------------------------------------------------------------ liste et affichage

    /// <summary>« Mes points » est coché. Non mémorisé : comme les minerais, rien n'est affiché au lancement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPoints))]
    private bool _isShown;

    /// <summary>Le menu « Couches » montre la liste des points à la place des couches.</summary>
    [ObservableProperty]
    private bool _isListPage;

    [ObservableProperty]
    private IReadOnlyList<PlanetPointItem> _items = [];

    [ObservableProperty]
    private string _count = "0";

    [ObservableProperty]
    private string _countText = "0 point";

    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>Points dessinés ; celui qu'on modifie est remplacé par le brouillon.</summary>
    public IReadOnlyList<PlanetUserPoint> ShownPoints =>
        !IsShown ? [] : Form is { IsEdit: true } form ? _session.Points.Where(p => p.Id != form.PointId).ToList() : _session.Points;

    /// <summary>Points illisibles ou non supprimés : bandeau sur la carte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _notice = "";

    public bool HasNotice => Notice.Length > 0;

    [RelayCommand]
    private void OpenList() => IsListPage = true;

    [RelayCommand]
    private void CloseList() => IsListPage = false;

    [RelayCommand]
    private void Choose(PlanetPointItem item)
    {
        if (!IsEditing)
        {
            PointChosen?.Invoke(this, item.Point);
        }
    }

    /// <summary>Lit les points enregistrés.</summary>
    public async Task LoadAsync()
    {
        try
        {
            SetPoints(await _store.LoadAsync());
            Notice = _store.SetAsideFile is { } file ? $"Vos points n'ont pas pu être relus. L'ancien fichier est gardé : {file}." : "";
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture des points de la carte impossible");
            Notice = $"Vos points n'ont pas pu être relus : {e.Message}";
        }
    }

    private void SetPoints(IReadOnlyList<PlanetUserPoint> points)
    {
        _session.Points = points;
        Items = points.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => new PlanetPointItem(p)).ToList();
        Count = PlanetMapFormat.Integer(points.Count);
        CountText = points.Count > 1 ? $"{Count} points" : $"{Count} point";
        IsEmpty = points.Count == 0;
        OnPropertyChanged(nameof(ShownPoints));
    }

    // ------------------------------------------------------------------ menu « Ajouter un point »

    [ObservableProperty]
    private bool _isAddOpen;

    /// <summary>Le joueur a une position connue.</summary>
    [ObservableProperty]
    private bool _canAddAtPlayer;

    /// <summary>Âge de la position du joueur, ou ce qu'il faut faire pour en avoir une.</summary>
    [ObservableProperty]
    private string _addAtPlayerText = "";

    /// <summary>Le relief est lu : un clic sur la carte donne aussi l'altitude.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddOnMapText))]
    private bool _canAddOnMap;

    public string AddOnMapText => CanAddOnMap ? "Cliquez ensuite à l'endroit voulu" : "Disponible une fois le Data.p4k lu";

    [RelayCommand]
    private void ToggleAdd() => IsAddOpen = !IsAddOpen;

    [RelayCommand]
    private void AddAtPlayer()
    {
        if (_position.Last is not { } player)
        {
            return;
        }
        Cancel();
        var form = NewForm();
        form.PlaceAtPlayer(player, AgeOf(player));
        Form = form;
    }

    [RelayCommand]
    private void AddOnMap()
    {
        Cancel();
        IsPlacing = true;
    }

    [RelayCommand]
    private void AddFromText()
    {
        Cancel();
        Import = new PlanetMapPointImportViewModel();
    }

    private PlanetMapPointFormViewModel NewForm() => PlanetMapPointFormViewModel.ForNew(DefaultName(), _server.Current, _session.Radius);

    /// <summary>« Point N », avec le premier numéro libre.</summary>
    private string DefaultName()
    {
        var names = _session.Points.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return Enumerable.Range(1, names.Count + 1).Select(i => $"Point {i}").First(n => !names.Contains(n));
    }

    private TimeSpan AgeOf(PlayerPosition player) => _ntp.Correct(DateTime.UtcNow) - player.Utc;

    // ------------------------------------------------------------------ saisie

    /// <summary>Le prochain clic sur la carte place un nouveau point.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(IsPickingPosition))]
    private bool _isPlacing;

    /// <summary>Formulaire ouvert, ou null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(HasForm), nameof(Draft), nameof(ShownPoints))]
    private PlanetMapPointFormViewModel? _form;

    /// <summary>« Coller un point » ouvert, ou null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(HasImport))]
    private PlanetMapPointImportViewModel? _import;

    public bool HasForm => Form is not null;

    public bool HasImport => Import is not null;

    /// <summary>Une saisie est en cours : elle remplace la fiche, et un clic sur la carte ne change pas la sélection.</summary>
    public bool IsEditing => IsPlacing || HasForm || HasImport;

    /// <summary>Un clic sur la carte place ou déplace le nouveau point.</summary>
    public bool IsPickingPosition => IsPlacing || Form is { IsOnMap: true };

    /// <summary>Point en cours de saisie, dessiné en pointillé.</summary>
    public PlanetUserPoint? Draft => Form?.Draft;

    /// <summary>Précision d'un clic au zoom actuel.</summary>
    public string PlacingHint => $"Précision {PlanetMapPointFormViewModel.PrecisionText(_metersPerPixel)} à ce zoom · zoomez pour être plus précis";

    partial void OnFormChanged(PlanetMapPointFormViewModel? value)
    {
        if (value is not null)
        {
            value.CanMoveToPlayer = CanAddAtPlayer;
            value.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PlanetMapPointFormViewModel.Draft))
                {
                    OnPropertyChanged(nameof(Draft));
                }
            };
        }
        OnPropertyChanged(nameof(IsPickingPosition));
    }

    /// <summary>Échelle de la carte, donnée après chaque zoom.</summary>
    public void SetScale(double metersPerPixel)
    {
        _metersPerPixel = metersPerPixel;
        OnPropertyChanged(nameof(PlacingHint));
    }

    /// <summary>Clic sur la carte pendant le placement : ouvre le formulaire, ou déplace le point s'il l'est déjà.</summary>
    /// <param name="altitude">Altitude du sol, en mètres.</param>
    public void PlaceOnMap(UnitVector direction, double altitude, double metersPerPixel)
    {
        if (!IsPickingPosition)
        {
            return;
        }
        var form = Form ?? NewForm();
        form.PlaceOnMap(direction, altitude, metersPerPixel);
        Form = form;
        IsPlacing = false;
    }

    [RelayCommand]
    private void Edit(PlanetUserPoint? point)
    {
        if (point is not null)
        {
            Cancel();
            Form = PlanetMapPointFormViewModel.ForEdit(point, _server.Current, _session.Radius);
        }
    }

    [RelayCommand]
    private void MoveToPlayer()
    {
        if (Form is { } form && _position.Last is { } player)
        {
            form.PlaceAtPlayer(player, AgeOf(player));
        }
    }

    /// <summary>Abandonne la saisie en cours et ferme le menu.</summary>
    [RelayCommand]
    private void Cancel()
    {
        IsAddOpen = false;
        IsPlacing = false;
        Form = null;
        Import = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Form is not { } form)
        {
            return;
        }
        var point = form.Draft;
        if (await StoreAsync(point) is { } error)
        {
            form.Error = error;
            return;
        }
        Cancel();
        IsShown = true;
        PointSaved?.Invoke(this, point);
    }

    /// <summary>« Ajouter ce point » : toujours un nouveau point, même si le texte a déjà été collé.</summary>
    [RelayCommand]
    private async Task AddImportedAsync()
    {
        if (Import is not { Preview.Point: { } point } import)
        {
            return;
        }
        if (await StoreAsync(point) is { } error)
        {
            import.Error = error;
            return;
        }
        Cancel();
        PointChosen?.Invoke(this, point);
    }

    /// <summary>Enregistre un point ; renvoie la raison d'un échec, à afficher.</summary>
    private async Task<string?> StoreAsync(PlanetUserPoint point)
    {
        try
        {
            SetPoints(await _store.SaveAsync(point));
            return null;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Enregistrement d'un point de la carte impossible");
            return $"Enregistrement impossible : {e.Message}";
        }
    }

    /// <summary>Supprime un point, une fois la suppression confirmée sur sa fiche.</summary>
    public async Task DeleteAsync(PlanetUserPoint point)
    {
        try
        {
            SetPoints(await _store.DeleteAsync(point.Id));
            PointDeleted?.Invoke(this, point);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Suppression d'un point de la carte impossible");
            Notice = $"Suppression impossible : {e.Message}";
        }
    }

    // ------------------------------------------------------------------ joueur

    /// <summary>La position du joueur ou son âge a changé.</summary>
    public void UpdatePosition()
    {
        var player = _position.Last;
        CanAddAtPlayer = player is not null;
        if (Form is { } form)
        {
            form.CanMoveToPlayer = CanAddAtPlayer;
        }
        if (player is null)
        {
            AddAtPlayerText = "Activez d'abord « Lecture écran » ou « Écoute »";
            return;
        }
        var age = AgeOf(player);
        AddAtPlayerText = player.Source == PlayerPositionSource.Screen ? $"Lue à l'écran il y a {PlanetMapFormat.Age(age)}"
            : player.ClockSynchronized || age > PlayerPosition.OldAfter ? $"Position d'il y a {PlanetMapFormat.Age(age)}"
            : "Heure réseau indisponible";
    }

    /// <summary>Le joueur a bougé ou a refait un relevé.</summary>
    public void OnPlayerMoved()
    {
        UpdatePosition();
        if (Form is { } form && _position.Last is { } player)
        {
            form.OnPlayerMoved(player, AgeOf(player));
        }
    }

    /// <summary>Le joueur a changé de serveur, ou est entré en jeu ou sorti du jeu.</summary>
    public void UpdateServer()
    {
        OnPropertyChanged(nameof(CurrentServer));
        Form?.SetCurrentServer(_server.Current);
    }
}
