using System.Globalization;
using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;
using StarXelem.Services.Scan;
using StarXelem.Services.Telemetry;
using StarXelem.ViewModels.Overlay;
using StarXelem.Views.Overlay;

namespace StarXelem.Services.Planet.Overlay;

public sealed class PlanetOverlayService : IPlanetOverlayService
{
    private const string SettingX = "MapOverlayX";
    private const string SettingY = "MapOverlayY";

    private readonly IPlanetTargetService _target;
    private readonly IPlayerPositionService _position;
    private readonly IScreenPositionService _screen;
    private readonly INetworkTimeService _ntp;
    private readonly IVehicleMotionService _motion;
    private readonly PlayerPositionEstimator _estimator;
    private readonly ISettingsService _settings;
    private readonly ILogger<PlanetOverlayService> _logger;

    // Instances propres à l'overlay : le scan garde les siennes, les deux déclencheurs sont actifs en même temps.
    private readonly Win32GlobalHotkeyService _hotkey;
    private readonly DirectInputJoystickService _joystick;
    private ScanTriggerSettings? _applied;

    private PlanetOverlayWindow? _window;
    private PlanetOverlayViewModel? _viewModel;
    private bool _isOpening;

    /// <summary>L'écoute de /showlocation a été lancée par l'overlay : il l'arrête en se fermant.</summary>
    private bool _ownsListening;

    public PlanetOverlayService(IPlanetTargetService target, IPlayerPositionService position, IScreenPositionService screen, INetworkTimeService ntp,
        IVehicleMotionService motion, PlayerPositionEstimator estimator, ISettingsService settings, ILoggerFactory loggers)
    {
        _target = target;
        _position = position;
        _screen = screen;
        _ntp = ntp;
        _motion = motion;
        _estimator = estimator;
        _settings = settings;
        _logger = loggers.CreateLogger<PlanetOverlayService>();
        _hotkey = new Win32GlobalHotkeyService(loggers.CreateLogger<Win32GlobalHotkeyService>());
        _joystick = new DirectInputJoystickService(loggers.CreateLogger<DirectInputJoystickService>());
        foreach (var trigger in new IScanTriggerService[] { _hotkey, _joystick })
        {
            trigger.Triggered += (_, _) => Dispatcher.UIThread.Post(Toggle);
            trigger.StatusChanged += (_, _) => TriggerStatusChanged?.Invoke(this, EventArgs.Empty);
        }
        _position.ListeningChanged += (_, _) =>
        {
            // arrêtée depuis la carte : si l'utilisateur la relance, elle est à lui
            if (!_position.IsListening)
            {
                _ownsListening = false;
            }
            UpdateMotion(IsOpen || _isOpening);
        };
        _screen.StateChanged += (_, _) => Dispatcher.UIThread.Post(() => UpdateMotion(IsOpen || _isOpening));
    }

    /// <summary>
    /// La télémétrie est lue tant que l'overlay est ouvert, et aussi overlay fermé si l'utilisateur a lancé l'écoute de /showlocation : le
    /// trajet depuis le dernier relevé reste ainsi compté (choix du 2026-12-23). Il en va de même pendant la lecture de la position à l'écran.
    /// </summary>
    private void UpdateMotion(bool isOverlayOpen)
    {
        if (isOverlayOpen || _position.IsListening || _screen.Status is ScreenReadStatus.Reading or ScreenReadStatus.Unreadable)
        {
            _motion.Start();
        }
        else
        {
            _motion.Stop();
        }
    }

    public bool IsOpen => _window is not null;

    public event EventHandler? IsOpenChanged;

    public ScanTriggerStatus TriggerStatus => _applied?.Kind == ScanTriggerKind.Joystick ? _joystick.Status : _hotkey.Status;

    public string? TriggerError { get; private set; }

    public event EventHandler? TriggerStatusChanged;

    public async Task StartAsync()
    {
        var settings = await ScanTriggerSettings.LoadAsync(_settings, TriggerSettingKeys.MapOverlay, ScanTriggerSettings.MapOverlayDefault).ConfigureAwait(false);
        if (!Apply(settings, out var error))
        {
            _logger.LogWarning("Impossible d'installer le déclencheur de l'overlay de la carte : {Error}", error);
        }
    }

    public async Task<(bool Success, string? Error)> ApplySettingsAsync(ScanTriggerSettings settings)
    {
        await settings.SaveAsync(_settings, TriggerSettingKeys.MapOverlay).ConfigureAwait(false);
        var ok = Apply(settings, out var error);
        return (ok, error);
    }

    private bool Apply(ScanTriggerSettings settings, out string? error)
    {
        _applied = settings;
        var hotkeyOk = _hotkey.TryApply(settings, out var hotkeyError);
        var joystickOk = _joystick.TryApply(settings, out var joystickError);
        TriggerError = error = hotkeyError ?? joystickError;
        TriggerStatusChanged?.Invoke(this, EventArgs.Empty);
        return hotkeyOk && joystickOk;
    }

    public void PauseTriggers()
    {
        _hotkey.Stop();
        _joystick.Stop();
    }

    public void ResumeTriggers()
    {
        if (_applied is { } settings)
        {
            Apply(settings, out _);
        }
    }

    public void Toggle()
    {
        if (_window is { } window)
        {
            window.Close();
        }
        else if (!_isOpening)
        {
            _ = OpenAsync();
        }
    }

    private async Task OpenAsync()
    {
        _isOpening = true;
        try
        {
            var saved = await LoadPositionAsync();
            string? listenError = null;
            if (!_position.IsListening)
            {
                _ownsListening = _position.StartListening(out listenError);
            }
            UpdateMotion(true);
            _viewModel = new PlanetOverlayViewModel(_target, _position, _screen, _ntp, _motion, _estimator);
            if (listenError is not null)
            {
                _viewModel.ShowError($"Écoute du presse-papiers impossible : {listenError}");
            }
            var window = new PlanetOverlayWindow { DataContext = _viewModel };
            window.ApplyPlacement(saved);
            _viewModel.WindowBounds = window.GetScreenBounds;
            window.Moved += (_, position) => _ = SavePositionAsync(position);
            window.Closed += OnClosed;
            _window = window;
            window.Show();
            IsOpenChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Ouverture de l'overlay de la carte impossible");
            Release();
        }
        finally
        {
            _isOpening = false;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        Release();
        IsOpenChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Release()
    {
        _window = null;
        _viewModel?.Dispose();
        _viewModel = null;
        if (_ownsListening)
        {
            _position.StopListening();
            _ownsListening = false;
        }
        UpdateMotion(false);
    }

    public void Shutdown()
    {
        PauseTriggers();
        _window?.Close();
    }

    private async Task<PixelPoint?> LoadPositionAsync()
    {
        try
        {
            var x = await _settings.GetAsync(SettingX);
            var y = await _settings.GetAsync(SettingY);
            return int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var px) && int.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out var py)
                ? new PixelPoint(px, py)
                : null;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Position de l'overlay de la carte non relue");
            return null;
        }
    }

    private async Task SavePositionAsync(PixelPoint position)
    {
        try
        {
            await _settings.SetAsync(SettingX, position.X.ToString(CultureInfo.InvariantCulture));
            await _settings.SetAsync(SettingY, position.Y.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Position de l'overlay de la carte non enregistrée");
        }
    }
}
