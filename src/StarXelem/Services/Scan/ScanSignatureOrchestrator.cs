using System.Diagnostics;
using Avalonia;
using Microsoft.Extensions.Logging;
using StarXelem.Constants;
using StarXelem.Data;
using StarXelem.Models;
using StarXelem.Services.Triggers;

namespace StarXelem.Services.Scan;

public class ScanSignatureOrchestrator : IScanSignatureOrchestrator
{
    private readonly GlobalTrigger _trigger;
    private readonly IScreenCaptureService _captureService;
    private readonly ISignatureReaderService _readerService;
    private readonly IMineralSignatureRepository _signatureRepository;
    private readonly IOverlayNotificationService _overlayService;
    private readonly ILogger<ScanSignatureOrchestrator> _logger;

    private int _running;

    public string? LastError => _trigger.Error;

    public event EventHandler? TriggerStatusChanged;

    public TriggerStatus TriggerStatus => _trigger.Status;

    public ScanSignatureOrchestrator(
        IGlobalHotkeyService hotkeyService,
        IJoystickTriggerService joystickService,
        IScreenCaptureService captureService,
        ISignatureReaderService readerService,
        IMineralSignatureRepository signatureRepository,
        IOverlayNotificationService overlayService,
        ISettingsService settingsService,
        ILogger<ScanSignatureOrchestrator> logger)
    {
        _captureService = captureService;
        _readerService = readerService;
        _signatureRepository = signatureRepository;
        _overlayService = overlayService;
        _logger = logger;

        _trigger = new GlobalTrigger(hotkeyService, joystickService, settingsService, TriggerSettingKeys.Scan, TriggerSettings.Default, logger);
        _trigger.Triggered += (_, _) => _ = RunOnceAsync();
        _trigger.StatusChanged += (_, _) => TriggerStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task StartAsync() => _trigger.StartAsync();

    public Task<(bool Success, string? Error)> ApplySettingsAsync(TriggerSettings settings) => _trigger.ApplySettingsAsync(settings);

    public void StopTriggers() => _trigger.Stop();

    public void PauseTriggers() => _trigger.Stop();

    public void ResumeTriggers() => _trigger.Resume();

    public async Task RunOnceAsync()
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            _logger.LogDebug("Scan déjà en cours, requête ignorée.");
            return;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var frame = await _captureService.CaptureGameWindowAsync().ConfigureAwait(false);
            if (frame == null)
            {
                _logger.LogWarning("Scan annulé : aucune capture d'écran disponible.");
                return;
            }

            var center = new PixelPoint(frame.ScreenX + frame.Bitmap.Width / 2, frame.ScreenY + frame.Bitmap.Height / 2);
            if (!_readerService.IsAvailable)
            {
                // Ex. Data.p4k pas encore chargé : l'icône de l'épingle, gabarit du détecteur, n'est pas encore lue.
                var reason = _readerService.UnavailableReason ?? "Scan indisponible";
                _logger.LogWarning("Scan impossible : {Reason}", reason);
                await _overlayService.ShowMessageAsync(reason, center).ConfigureAwait(false);
                return;
            }

            var candidates = await _readerService.FindSignatureCandidatesAsync(frame).ConfigureAwait(false);
            if (candidates.Count == 0)
            {
                _logger.LogInformation("Scan : aucune signature détectée à l'écran ({Elapsed}ms).", sw.ElapsedMilliseconds);
                await _overlayService.ShowMessageAsync("Aucune signature lisible", center).ConfigureAwait(false);
                return;
            }

            foreach (var candidate in candidates)
            {
                var rows = await _signatureRepository.FindBySignatureAsync(candidate.Value, ScanConstants.SignatureTolerance).ConfigureAwait(false);
                if (rows.Count == 0) continue;

                await _overlayService.ShowAsync(new SignatureMatch(candidate, rows)).ConfigureAwait(false);
                _logger.LogInformation("Scan : signature {Value} → {Count} correspondance(s) affichée(s) en {Elapsed}ms.", candidate.Value, rows.Count, sw.ElapsedMilliseconds);
                return;
            }

            // Valeur lue mais absente de la base : on l'affiche quand même, avec les voisins les plus proches.
            // C'est ce qui permet de collecter en jeu les cas qui contredisent la formule "N × signature de base".
            var best = candidates[0];
            var neighbours = await _signatureRepository.FindNearestAsync(best.Value, ScanConstants.UnknownSignatureNeighbours).ConfigureAwait(false);
            await _overlayService.ShowUnknownAsync(best, neighbours).ConfigureAwait(false);
            _logger.LogInformation("Scan : signature {Value} inconnue en base ({Count} candidat(s), {Elapsed}ms).", best.Value, candidates.Count, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur pendant le pipeline de scan de signature.");
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }
}
