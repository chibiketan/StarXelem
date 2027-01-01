using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;
using StarXelem.Services.Telemetry;

namespace StarXelem.ViewModels.Overlay;

/// <summary>Overlay de guidage de la carte de Nyx I : recalcule son contenu dix fois par seconde (cap et vitesse du vaisseau, âge de la position).</summary>
public sealed partial class PlanetOverlayViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(8);

    private readonly IPlanetTargetService _target;
    private readonly IPlayerPositionService _position;
    private readonly IScreenPositionService _screen;
    private readonly INetworkTimeService _ntp;
    private readonly IVehicleMotionService _motion;
    private readonly PlayerPositionEstimator _estimator;
    private readonly ICurrentServerService _server;
    private readonly DispatcherTimer _timer;
    private DateTime _errorUntil;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNeutral), nameof(IsWarning), nameof(HasUnit), nameof(HasName), nameof(HasGuidance), nameof(HasCompass), nameof(IsTurnRight),
        nameof(IsTurnLeft), nameof(IsAhead), nameof(TargetHeadingText), nameof(VehicleHeadingText), nameof(TabValueText), nameof(HasTravelled),
        nameof(HasServerWarning))]
    private PlanetOverlayState _state;

    /// <summary>Copie refusée ou écoute impossible, affichée quelques secondes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    /// <summary>L'overlay cache la position que StarXelem lit à l'écran.</summary>
    [ObservableProperty]
    private bool _isHidingReadArea;

    /// <summary>Donne la place de la fenêtre, en pixels de l'écran.</summary>
    public Func<PixelRect>? WindowBounds { get; set; }

    public PlanetOverlayViewModel(IPlanetTargetService target, IPlayerPositionService position, IScreenPositionService screen, INetworkTimeService ntp,
        IVehicleMotionService motion, PlayerPositionEstimator estimator, ICurrentServerService server)
    {
        _target = target;
        _position = position;
        _screen = screen;
        _ntp = ntp;
        _motion = motion;
        _estimator = estimator;
        _server = server;
        _state = Compute();
        _position.CopyRejected += OnCopyRejected;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Refresh());
        _timer.Start();
    }

    public bool IsNeutral => State.Kind is PlanetOverlayKind.NoTarget or PlanetOverlayKind.Waiting;

    public bool IsWarning => State.Kind == PlanetOverlayKind.OldPosition;

    /// <summary>Distance de l'onglet, précédée de « ~ » quand elle est estimée.</summary>
    public string TabValueText => Mark(State.TabValue);

    public bool HasTravelled => State.TravelledText.Length > 0;

    public bool HasUnit => State.TabUnit.Length > 0;

    public bool HasServerWarning => State.ServerWarning.Length > 0;

    public bool HasName => State.Name.Length > 0;

    public bool HasGuidance => State.TargetHeading is not null;

    public bool HasCompass => State.Turn is not null;

    public bool IsAhead => State.IsAhead;

    public bool IsTurnRight => State.Turn > 0 && !IsAhead;

    public bool IsTurnLeft => State.Turn <= 0 && !IsAhead;

    public string TargetHeadingText => Mark(HeadingText(State.TargetHeading));

    public string VehicleHeadingText => HeadingText(State.VehicleHeading);

    private static string HeadingText(double? heading) => heading is { } h ? PlanetMapFormat.Heading(h) : "";

    private string Mark(string value) => State.IsEstimated ? $"~ {value}" : value;

    public bool HasError => Error.Length > 0;

    public void ShowError(string message)
    {
        Error = message;
        _errorUntil = DateTime.UtcNow + ErrorDuration;
    }

    private void OnCopyRejected(object? sender, string reason) => Dispatcher.UIThread.Post(() => ShowError($"Copie refusée : {reason}"));

    private PlanetOverlayState Compute() =>
        PlanetOverlayState.Build(_target.Target, _position.Last, _motion.Heading, _ntp.Correct(DateTime.UtcNow), _position.IsListening,
            _estimator.Current, _screen.IsEnabled ? new ScreenReadInfo(_screen.Interval, _screen.Status) : null, _server.Current);

    private void Refresh()
    {
        // record : aucune notification tant que rien ne change à l'écran
        State = Compute();
        IsHidingReadArea = _screen.IsEnabled && _screen.ReadArea is { } area && WindowBounds?.Invoke() is { } bounds && bounds.Intersects(area);
        if (HasError && DateTime.UtcNow > _errorUntil)
        {
            Error = "";
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _position.CopyRejected -= OnCopyRejected;
    }
}
