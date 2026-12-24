using System.Globalization;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using StarXelem.Services;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Position.Screen;
using StarXelem.Services.Scan;
using StarXelem.ViewModels.Popup;
using FluentAvalonia.UI.Controls;

namespace StarXelem.ViewModels;

/// <summary>
/// ViewModel pour la page de paramètres de l'application.
/// </summary>
public partial class SettingsTabViewModel : PageViewModelBase
{
    private const string ApiKeySettingName = "ApiKey";
    private readonly ISettingsService _settingsService;
    private readonly IGrpcDataCache _dataCache;
    private readonly IScanSignatureOrchestrator _scanOrchestrator;
    private readonly ISignatureReaderService _readerService;
    private readonly IOverlayNotificationService _overlayService;
    private readonly IJoystickTriggerService _joystickService;
    private readonly IPlanetOverlayService _mapOverlay;
    private readonly IScreenPositionService _screenPosition;
    private readonly ILogger<SettingsTabViewModel> _logger;

    [ObservableProperty]
    private string _apiKey = string.Empty;

    /// <summary>Résultat du dernier vidage du cache, affiché sous le bouton ; <c>null</c> avant tout vidage.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCacheStatus))]
    private string? _cacheStatus;

    public bool HasCacheStatus => CacheStatus != null;

    /// <summary>Résultat de la dernière demande de reconstruction, affiché sous le bouton ; <c>null</c> avant toute demande.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRebuildStatus))]
    private string? _rebuildStatus;

    public bool HasRebuildStatus => RebuildStatus != null;

    [ObservableProperty]
    private bool _saved = false;

    [ObservableProperty]
    private bool _scanEnabled = true;

    /// <summary>Déclencheur en cours d'édition (clavier ou joystick). <c>Enabled</c> est porté séparément par <see cref="ScanEnabled"/>.</summary>
    [ObservableProperty]
    private ScanTriggerSettings _scanTrigger = ScanTriggerSettings.Default;

    [ObservableProperty]
    private string? _scanError;

    [ObservableProperty]
    private bool _scanSaved;

    [ObservableProperty]
    private bool _isTriggerDeviceMissing;

    [ObservableProperty]
    private bool _mapOverlayEnabled = true;

    /// <summary>Déclencheur de l'overlay de la carte en cours d'édition.</summary>
    [ObservableProperty]
    private ScanTriggerSettings _mapOverlayTrigger = ScanTriggerSettings.MapOverlayDefault;

    [ObservableProperty]
    private string? _mapOverlayError;

    [ObservableProperty]
    private bool _mapOverlaySaved;

    [ObservableProperty]
    private bool _isMapOverlayDeviceMissing;

    /// <summary>Rythmes proposés pour la lecture de la position à l'écran ; appliqués et enregistrés au clic.</summary>
    public IReadOnlyList<FilterChipViewModel> ScreenIntervals { get; }

    private void SetScreenInterval(string? key) => _ = _screenPosition.SetIntervalAsync(int.Parse(key!, CultureInfo.InvariantCulture));

    private void UpdateScreenInterval()
    {
        var current = ((int)_screenPosition.Interval.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        foreach (var chip in ScreenIntervals)
        {
            chip.IsSelected = chip.Key == current;
        }
    }

    public bool IsReaderAvailable => _readerService.IsAvailable;
    public string? ReaderUnavailableReason => _readerService.UnavailableReason;

    /// <summary>Fourni au contrôle de saisie pour capturer le prochain bouton de joystick pressé.</summary>
    public Func<CancellationToken, Task<JoystickBinding?>> JoystickCaptureProvider { get; }

    /// <summary>Suspend le déclencheur actif pendant la saisie d'un nouveau déclencheur (cf. TriggerCaptureBox).</summary>
    public Action PauseTriggerAction { get; }

    /// <summary>Réinstalle le déclencheur suspendu par <see cref="PauseTriggerAction"/>.</summary>
    public Action ResumeTriggerAction { get; }

    public override string Name => "Paramètres";
    protected override string NavIconData => "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z";
    public override IVisualSourceViewModel Icon => new FluentIconVisualViewModel(FluentIcons.Common.Symbol.Settings);

    public SettingsTabViewModel(
        ISettingsService settingsService,
        IGrpcDataCache dataCache,
        IScanSignatureOrchestrator scanOrchestrator,
        ISignatureReaderService readerService,
        IOverlayNotificationService overlayService,
        IJoystickTriggerService joystickService,
        IPlanetOverlayService mapOverlay,
        IScreenPositionService screenPosition,
        ILogger<SettingsTabViewModel> logger)
    {
        _settingsService = settingsService;
        _dataCache = dataCache;
        _scanOrchestrator = scanOrchestrator;
        _readerService = readerService;
        _overlayService = overlayService;
        _joystickService = joystickService;
        _mapOverlay = mapOverlay;
        _screenPosition = screenPosition;
        ScreenIntervals = IScreenPositionService.IntervalChoices
            .Select(s => new FilterChipViewModel(s.ToString(CultureInfo.InvariantCulture), $"{s} s", key => SetScreenInterval(key)))
            .ToList();
        UpdateScreenInterval();
        _screenPosition.StateChanged += (_, _) => Dispatcher.UIThread.Post(UpdateScreenInterval);
        _logger = logger;

        JoystickCaptureProvider = ct => _joystickService.CaptureNextButtonAsync(ct);
        // les deux déclencheurs : la combinaison de l'un doit pouvoir être saisie dans le champ de l'autre
        PauseTriggerAction = () =>
        {
            _scanOrchestrator.PauseTriggers();
            _mapOverlay.PauseTriggers();
        };
        ResumeTriggerAction = () =>
        {
            _scanOrchestrator.ResumeTriggers();
            _mapOverlay.ResumeTriggers();
        };
        _mapOverlay.TriggerStatusChanged += (_, _) => Dispatcher.UIThread.Post(UpdateTriggerStatus);
        _scanOrchestrator.TriggerStatusChanged += (_, _) => Dispatcher.UIThread.Post(UpdateTriggerStatus);
        // La lecture devient possible une fois le Data.p4k chargé (icône de l'épingle) : l'avertissement suit.
        _readerService.AvailabilityChanged += (_, _) => Dispatcher.UIThread.Post(UpdateReaderAvailability);
    }

    private void UpdateReaderAvailability()
    {
        OnPropertyChanged(nameof(IsReaderAvailable));
        OnPropertyChanged(nameof(ReaderUnavailableReason));
    }

    private void UpdateTriggerStatus()
    {
        IsTriggerDeviceMissing = _scanOrchestrator.TriggerStatus == ScanTriggerStatus.DeviceNotConnected;
        IsMapOverlayDeviceMissing = _mapOverlay.TriggerStatus == ScanTriggerStatus.DeviceNotConnected;
    }

    protected override async Task OnShowAsync()
    {
        try
        {
            var savedKey = await _settingsService.GetAsync(ApiKeySettingName);
            ApiKey = savedKey ?? string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de charger la clé API depuis le service de paramètres");
        }

        try
        {
            var scanSettings = await ScanTriggerSettings.LoadAsync(_settingsService).ConfigureAwait(false);
            ScanEnabled = scanSettings.Enabled;
            ScanTrigger = scanSettings;
            var overlaySettings = await ScanTriggerSettings.LoadAsync(_settingsService, TriggerSettingKeys.MapOverlay, ScanTriggerSettings.MapOverlayDefault).ConfigureAwait(false);
            MapOverlayEnabled = overlaySettings.Enabled;
            MapOverlayTrigger = overlaySettings;
            // raccourci refusé au démarrage (déjà pris par une autre application) : rien d'autre ne le signale
            MapOverlayError = _mapOverlay.TriggerError;
            await Dispatcher.UIThread.InvokeAsync(UpdateTriggerStatus);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de charger les paramètres du déclencheur de scan");
        }
    }

    [RelayCommand]
    private async Task SaveApiKeyAsync()
    {
        try
        {
            await _settingsService.SetAsync(ApiKeySettingName, ApiKey);
            Saved = true;
            await Task.Delay(2000);
            Saved = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de sauvegarder la clé API");
            WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
                showCloseButton: true,
                viewModel: new MessagePopupContentViewModel
                {
                    Title = "Erreur de sauvegarde",
                    Message = "La clé API n'a pas pu être sauvegardée."
                }
            ));
        }
    }

    /// <summary>Supprime toutes les données du jeu enregistrées (objets, vaisseaux, loadouts, réputations, blueprints obtenus).</summary>
    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        CacheStatus = null;
        if (await _dataCache.ClearAsync())
        {
            CacheStatus = $"Cache vidé à {DateTime.Now:HH:mm}";
            return;
        }

        ShowError("Cache non vidé",
            "Le cache n'a pas pu être vidé. Il est peut-être utilisé par une autre fenêtre de StarXelem : fermez-la, puis réessayez.");
    }

    /// <summary>Reconstruit la base locale à partir du Data.p4k, même si elle semble à jour.</summary>
    [RelayCommand]
    private async Task RebuildDatabaseAsync()
    {
        RebuildStatus = null;
        try
        {
            var isRebuilt = await WeakReferenceMessenger.Default.Send(new RebuildDatabaseMessage());
            RebuildStatus = isRebuilt
                ? $"Base de données reconstruite à {DateTime.Now:HH:mm}"
                : "Aucun fichier Data.p4k chargé : la base sera reconstruite à son prochain chargement";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reconstruction de la base de données impossible");
            ShowError("Reconstruction impossible",
                $"La base de données n'a pas pu être reconstruite : {ex.Message}\nElle sera de nouveau reconstruite au prochain lancement de StarXelem.");
        }
    }

    private static void ShowError(string title, string message)
    {
        WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
            showCloseButton: true,
            viewModel: new MessagePopupContentViewModel { Title = title, Message = message }));
    }

    [RelayCommand]
    private async Task SaveScanHotkeyAsync()
    {
        ScanError = null;

        var settings = ScanTrigger with { Enabled = ScanEnabled };
        ScanError = await CheckTriggerAsync(settings, TriggerSettingKeys.MapOverlay, ScanTriggerSettings.MapOverlayDefault, "de l'overlay de la carte");
        if (ScanError != null)
        {
            return;
        }

        var (success, error) = await _scanOrchestrator.ApplySettingsAsync(settings).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(UpdateTriggerStatus);

        if (!success)
        {
            ScanError = error;
            return;
        }

        ScanSaved = true;
        await Task.Delay(2000).ConfigureAwait(false);
        ScanSaved = false;
    }

    [RelayCommand]
    private async Task SaveMapOverlayTriggerAsync()
    {
        var settings = MapOverlayTrigger with { Enabled = MapOverlayEnabled };
        MapOverlayError = await CheckTriggerAsync(settings, TriggerSettingKeys.Scan, ScanTriggerSettings.Default, "du scan de signature");
        if (MapOverlayError != null)
        {
            return;
        }

        var (success, error) = await _mapOverlay.ApplySettingsAsync(settings).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(UpdateTriggerStatus);
        if (!success)
        {
            MapOverlayError = error;
            return;
        }

        MapOverlaySaved = true;
        await Task.Delay(2000).ConfigureAwait(false);
        MapOverlaySaved = false;
    }

    /// <summary>Raison de refuser un déclencheur, ou <c>null</c> ; il ne doit pas être celui de l'autre fonction.</summary>
    private async Task<string?> CheckTriggerAsync(ScanTriggerSettings settings, TriggerSettingKeys otherKeys, ScanTriggerSettings otherDefault, string otherName)
    {
        if (settings.Kind == ScanTriggerKind.Keyboard && settings.Modifiers == KeyModifiers.None)
        {
            return "Choisissez au moins un modificateur (Ctrl, Alt ou Shift).";
        }

        if (settings.Kind == ScanTriggerKind.Joystick && settings.Joystick == null)
        {
            return "Aucun bouton de joystick sélectionné.";
        }

        var other = await ScanTriggerSettings.LoadAsync(_settingsService, otherKeys, otherDefault);
        return settings.ConflictsWith(other) ? $"Ce déclencheur est déjà celui {otherName} : choisissez-en un autre." : null;
    }

    [RelayCommand]
    private async Task TestScanAsync()
    {
        await _scanOrchestrator.RunOnceAsync().ConfigureAwait(false);
    }

    [RelayCommand]
    private async Task TestOverlayAsync()
    {
        var desktop = Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
        var bounds = desktop?.MainWindow?.Screens?.Primary?.WorkingArea ?? new Avalonia.PixelRect(0, 0, 1920, 1080);
        var center = new Avalonia.PixelRect(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2, 10, 10);

        var fakeCandidate = new Models.SignatureCandidate(21350, "21,350", center, 1.0);
        var fakeRow = new Data.MineralSignatureEntity
        {
            MineralName = "Iron", MineralKey = "iron", Rarity = "Common",
            MiningType = nameof(Services.Mining.MiningKind.ShipOrSurface),
            BaseSignature = 4270, ClusterSize = 5, Signature = 21350,
        };

        await _overlayService.ShowAsync(new Models.SignatureMatch(fakeCandidate, new[] { fakeRow })).ConfigureAwait(false);
    }
}
