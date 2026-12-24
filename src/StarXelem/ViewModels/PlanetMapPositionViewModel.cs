using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;

namespace StarXelem.ViewModels;

/// <summary>Position du joueur : écoute de <c>/showlocation</c>, lecture à l'écran, trace et bandeau.</summary>
public sealed partial class PlanetMapPositionViewModel : ObservableObject
{
    /// <summary>Déplacement, en mètres, à partir duquel une position lue à l'écran met à jour la fiche affichée.</summary>
    private const double MinStep = 10;

    private readonly IPlayerPositionService _position;
    private readonly IScreenPositionService _screenPosition;
    private readonly INetworkTimeService _ntp;
    private DispatcherTimer? _ageTimer;

    /// <summary>Position signalée par le dernier <see cref="Moved"/>.</summary>
    private PlayerPosition? _reportedPlayer;

    /// <summary>Fin de l'affichage de <see cref="PositionError"/>.</summary>
    private DateTime _errorUntil;

    public PlanetMapPositionViewModel(IPlayerPositionService position, IScreenPositionService screenPosition, INetworkTimeService ntp)
    {
        _position = position;
        _screenPosition = screenPosition;
        _ntp = ntp;
    }

    /// <summary>Le joueur a bougé assez pour refaire la fiche affichée.</summary>
    public event EventHandler? Moved;

    [ObservableProperty]
    private PlayerPosition? _player;

    [ObservableProperty]
    private IReadOnlyList<PlayerPosition> _trail = [];

    [ObservableProperty]
    private bool _isListening;

    /// <summary>Lecture régulière de la position à l'écran.</summary>
    [ObservableProperty]
    private bool _isReadingScreen;

    /// <summary>Raison pour laquelle aucune position n'est lue à l'écran, ou vide.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScreenHint))]
    private string _screenHint = "";

    public bool HasScreenHint => ScreenHint.Length > 0;

    /// <summary>Bandeau de position (en haut à gauche de la carte).</summary>
    [ObservableProperty]
    private string _positionBanner = "Pas encore de position";

    [ObservableProperty]
    private bool _isPositionOld;

    [ObservableProperty]
    private bool _hasPosition;

    /// <summary>Dernière copie refusée, affichée quelques secondes sous le bandeau.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPositionError))]
    private string _positionError = "";

    public bool HasPositionError => PositionError.Length > 0;

    /// <summary>Commence à suivre les relevés ; appelé au premier affichage de l'écran.</summary>
    public void Start()
    {
        _position.PositionReceived += (_, _) => Dispatcher.UIThread.Post(ReadPosition);
        _position.CopyRejected += (_, reason) => Dispatcher.UIThread.Post(() => ShowPositionError(reason));
        _position.ListeningChanged += (_, _) => Dispatcher.UIThread.Post(() => IsListening = _position.IsListening);
        _ntp.StatusChanged += (_, _) => Dispatcher.UIThread.Post(UpdatePositionBanner);
        IsListening = _position.IsListening;
        _screenPosition.StateChanged += (_, _) => Dispatcher.UIThread.Post(UpdateScreenState);
        UpdateScreenState();
        ReadPosition();
        _ageTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => UpdatePositionBanner());
        _ageTimer.Start();
    }

    private void ReadPosition()
    {
        Player = _position.Last;
        Trail = _position.History.ToList();
        HasPosition = Player is not null;
        UpdatePositionBanner();
        // une lecture par seconde : la fiche n'est refaite que si le joueur a bougé
        if (Player is not { Source: PlayerPositionSource.Screen } p || _reportedPlayer is not { } last
            || PlanetMath.Distance(p.X, p.Y, p.Z, last.X, last.Y, last.Z) >= MinStep)
        {
            _reportedPlayer = Player;
            Moved?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateScreenState()
    {
        IsReadingScreen = _screenPosition.IsEnabled;
        ScreenHint = _screenPosition.Status is ScreenReadStatus.GameNotFound or ScreenReadStatus.Unreadable
            ? PlanetOverlayState.ScreenHint(_screenPosition.Status)
            : "";
    }

    /// <summary>« Lecture écran » : lit régulièrement la position affichée par <c>r_DisplayInfo 1</c> ; le choix est gardé d'une session à l'autre.</summary>
    [RelayCommand]
    private Task ToggleScreenReadingAsync() => _screenPosition.SetEnabledAsync(!_screenPosition.IsEnabled);

    private void ShowPositionError(string reason)
    {
        PositionError = $"Copie refusée : {reason}";
        _errorUntil = DateTime.UtcNow.AddSeconds(8);
    }

    private void UpdatePositionBanner()
    {
        if (PositionError.Length > 0 && DateTime.UtcNow > _errorUntil)
        {
            PositionError = "";
        }
        var clock = _ntp.RoundTrip is { } rt && _ntp.IsSynchronized
            ? $"heure NTP ±{Math.Max(1, Math.Round(rt.TotalMilliseconds / 2)):0} ms"
            : "heure du PC, NTP indisponible";
        if (Player is not { } p)
        {
            IsPositionOld = false;
            PositionBanner = $"Pas encore de position · {clock}";
            return;
        }
        var age = _ntp.Correct(DateTime.UtcNow) - p.Utc;
        IsPositionOld = age > PlayerPosition.OldAfter;
        if (p.Source == PlayerPositionSource.Screen)
        {
            PositionBanner = $"Position lue à l'écran il y a {PlanetMapFormat.Age(age)}";
            return;
        }
        PositionBanner = $"Position d'il y a {PlanetMapFormat.Age(age)} · {clock}";
    }

    /// <summary>« Écoute /showlocation » : écoute du presse-papiers, sur clic seulement.</summary>
    [RelayCommand]
    private void ToggleListening()
    {
        if (_position.IsListening)
        {
            _position.StopListening();
        }
        else if (!_position.StartListening(out var error))
        {
            ShowPositionError(error ?? "écoute du presse-papiers impossible");
        }
        IsListening = _position.IsListening;
    }
}
