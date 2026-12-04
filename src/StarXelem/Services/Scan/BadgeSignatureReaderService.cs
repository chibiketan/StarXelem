using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

using Avalonia;
using Microsoft.Extensions.Logging;
using SkiaSharp;

using StarXelem.Constants;
using StarXelem.Models;

namespace StarXelem.Services.Scan;

/// <summary>
/// Lecture de la signature radar du HUD : détecteur d'épingle (<see cref="BadgeDetector"/>) puis lecteur ONNX entraîné
/// sur les polices du jeu (<see cref="BadgeReader"/>). La lecture la plus sûre parmi les candidats est gardée, sans
/// seuil de confiance. L'icône de l'épingle, gabarit du détecteur, est lue dans le <c>Data.p4k</c> dès qu'il est
/// chargé : le scan est indisponible avant. Voir <c>Documents/Plans/2026-12-04-scan-lecteur-police-jeu.md</c>.
/// </summary>
public sealed class BadgeSignatureReaderService : ISignatureOcrService, IDisposable
{
    // Capture fictive du premier passage (hors scan), qui absorbe la compilation JIT et l'initialisation d'OnnxRuntime.
    private const int WarmUpWidth = 1920;
    private const int WarmUpHeight = 1080;

    private readonly IP4kService _p4kService;
    private readonly ILogger<BadgeSignatureReaderService> _logger;
    private readonly Task _readerLoading;
    private volatile BadgeReader? _reader;
    private volatile BadgeDetector? _detector;
    private volatile string? _readerError;
    private volatile string? _pinError;
    private int _pinLoading;
    private int _generation;

    /// <summary>
    /// Crée le service : le modèle est chargé en arrière-plan, l'icône de l'épingle dès que le <c>Data.p4k</c> est ouvert.
    /// </summary>
    /// <param name="p4kService">Accès au <c>Data.p4k</c>, source de l'icône de l'épingle.</param>
    /// <param name="logger">Journal.</param>
    public BadgeSignatureReaderService(IP4kService p4kService, ILogger<BadgeSignatureReaderService> logger)
    {
        _p4kService = p4kService;
        _logger = logger;
        _p4kService.PropertyChanged += OnP4kPropertyChanged;
        _readerLoading = Task.Run(LoadReader);
        if (IsOpen(_p4kService.FileLoadState))
        {
            _ = LoadPinIconAsync();
        }
    }

    /// <inheritdoc />
    public event EventHandler? AvailabilityChanged;

    /// <inheritdoc />
    public bool IsAvailable => _reader is not null && _detector is not null;

    /// <inheritdoc />
    public string? UnavailableReason
    {
        get
        {
            if (_readerError is not null)
            {
                return _readerError;
            }

            if (_reader is null)
            {
                return "Scan indisponible : modèle de lecture en cours de chargement";
            }

            if (_detector is not null)
            {
                return null;
            }

            return _pinError ?? (_p4kService.FileLoadState == P4kService.P4kFileLoadState.Loading || IsOpen(_p4kService.FileLoadState)
                ? "Scan indisponible : Data.p4k en cours de chargement"
                : "Scan indisponible : Data.p4k non chargé");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SignatureCandidate>> FindSignatureCandidatesAsync(CapturedFrame frame, CancellationToken ct = default)
    {
        var reader = _reader;
        var detector = _detector;
        if (reader is null || detector is null)
        {
            _logger.LogWarning("Lecture du badge impossible : {Reason}", UnavailableReason);
            return [];
        }

        return await Task.Run(() => Read(frame, reader, detector), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _p4kService.PropertyChanged -= OnP4kPropertyChanged;
        _reader?.Dispose();
    }

    private static bool IsOpen(P4kService.P4kFileLoadState state)
    {
        return state is P4kService.P4kFileLoadState.Loaded or P4kService.P4kFileLoadState.CacheLoading or P4kService.P4kFileLoadState.CacheLoaded;
    }

    private IReadOnlyList<SignatureCandidate> Read(CapturedFrame frame, BadgeReader reader, BadgeDetector detector)
    {
        var watch = Stopwatch.StartNew();
        var luminance = ScanPlane.FromLuminance(frame.Bitmap);
        var luminanceMs = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var candidates = detector.Detect(luminance);
        var detectionMs = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var readings = reader.Read(luminance, candidates);
        var readingMs = watch.Elapsed.TotalMilliseconds;

        _logger.LogInformation(
            "Badge ({Width}x{Height}) : {Readings} ; luminance {Luminance:F0} ms, détection {Detection:F0} ms, lecture {Reading:F1} ms.",
            frame.Bitmap.Width,
            frame.Bitmap.Height,
            readings.Count == 0 ? "aucun candidat" : string.Join(" | ", readings.Select(r => $"{(r.Text.Length == 0 ? "∅" : r.Text)} {r.Confidence:F2}")),
            luminanceMs,
            detectionMs,
            readingMs);
        SaveDebugCrops(reader, luminance, candidates);

        var best = BadgeReader.SelectBest(readings);
        if (best?.Value is not { } value)
        {
            return [];
        }

        return [new SignatureCandidate(value, best.Text, ToScreenBounds(frame, reader.Metadata.Crop, best.Candidate))];
    }

    // Zone lue par le modèle, en coordonnées écran : l'overlay se place sous son bord bas, comme sous la boîte de l'OCR.
    private static PixelRect ToScreenBounds(CapturedFrame frame, BadgeReaderMetadata.CropSpec crop, BadgeCandidate candidate)
    {
        var p = candidate.PinHeight;
        var left = (int)Math.Round(candidate.CenterX + crop.Left * p);
        var top = (int)Math.Round(candidate.CenterY + crop.Top * p);
        var right = (int)Math.Round(candidate.CenterX + crop.Right * p);
        var bottom = (int)Math.Round(candidate.CenterY + crop.Bottom * p);
        return new PixelRect(frame.ScreenX + left, frame.ScreenY + top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    private void LoadReader()
    {
        try
        {
            var watch = Stopwatch.StartNew();
            var reader = BadgeReader.LoadEmbedded();
            _reader = reader;
            _logger.LogInformation(
                "Lecteur de badge chargé en {Elapsed} ms (modèle du {TrainedAt}, {Fonts} polices).",
                watch.ElapsedMilliseconds,
                reader.Metadata.TrainedAt,
                reader.Metadata.GameAssets.BadgeFonts?.Count ?? 1);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Le modèle de lecture du badge n'a pas pu être chargé.");
            _readerError = "Scan indisponible : le modèle de lecture n'a pas pu être chargé";
        }
        finally
        {
            RaiseAvailabilityChanged();
        }
    }

    private async Task LoadPinIconAsync()
    {
        if (Interlocked.Exchange(ref _pinLoading, 1) == 1)
        {
            return;
        }

        var generation = Volatile.Read(ref _generation);
        try
        {
            await _readerLoading.ConfigureAwait(false);
            var detector = await Task.Run(CreateDetector).ConfigureAwait(false);
            if (generation == Volatile.Read(ref _generation))
            {
                _detector = detector;
                _pinError = null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Icône de l'épingle illisible dans le Data.p4k ({Path}).", ScanConstants.PinIconP4kPath);
            if (generation == Volatile.Read(ref _generation))
            {
                _pinError = "Scan indisponible : icône de l'épingle introuvable dans le Data.p4k";
            }
        }
        finally
        {
            Interlocked.Exchange(ref _pinLoading, 0);
            RaiseAvailabilityChanged();
        }

        // Un autre Data.p4k a été ouvert pendant la lecture : on relit l'icône dans le nouveau fichier.
        if (generation != Volatile.Read(ref _generation) && _detector is null && IsOpen(_p4kService.FileLoadState))
        {
            await LoadPinIconAsync().ConfigureAwait(false);
        }
    }

    private BadgeDetector CreateDetector()
    {
        var watch = Stopwatch.StartNew();
        byte[] svg;
        using (var stream = _p4kService.P4KFileSystem.OpenRead(ScanConstants.PinIconP4kPath))
        using (var memory = new MemoryStream())
        {
            stream.CopyTo(memory);
            svg = memory.ToArray();
        }

        var reader = _reader;
        var hash = Convert.ToHexStringLower(SHA256.HashData(svg));
        var trainedHash = reader?.Metadata.GameAssets.PinIcon.Sha256;
        if (trainedHash is not null && !hash.Equals(trainedHash, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "L'icône de l'épingle du Data.p4k ({Hash}) diffère de celle de l'entraînement ({TrainedHash}) : relancer scan-assets puis le banc scan-read.",
                hash,
                trainedHash);
        }

        string text;
        using (var textReader = new StreamReader(new MemoryStream(svg), Encoding.UTF8))
        {
            text = textReader.ReadToEnd();
        }

        var detector = new BadgeDetector(text);
        if (reader is not null)
        {
            var blank = new ScanPlane(WarmUpWidth, WarmUpHeight);
            detector.Detect(blank);
            reader.Read(blank, [new BadgeCandidate(WarmUpWidth / 2.0, WarmUpHeight / 2.0, ScanConstants.DetectorTemplatePinHeight, 0, 0, 0)]);
        }

        _logger.LogInformation("Icône de l'épingle lue dans le Data.p4k : détecteur prêt en {Elapsed} ms.", watch.ElapsedMilliseconds);
        return detector;
    }

    private void OnP4kPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IP4kService.FileLoadState))
        {
            return;
        }

        if (IsOpen(_p4kService.FileLoadState))
        {
            if (_detector is null)
            {
                _ = LoadPinIconAsync();
            }
        }
        else
        {
            // Autre Data.p4k choisi (LIVE ↔ PTU) ou chargement interrompu : l'icône sera relue au prochain chargement.
            Interlocked.Increment(ref _generation);
            _detector = null;
            _pinError = null;
        }

        RaiseAvailabilityChanged();
    }

    private void RaiseAvailabilityChanged()
    {
        AvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SaveDebugCrops(BadgeReader reader, ScanPlane luminance, IReadOnlyList<BadgeCandidate> candidates)
    {
        var debugDir = Environment.GetEnvironmentVariable(ScanConstants.DebugDirEnvVar);
        if (string.IsNullOrWhiteSpace(debugDir))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(debugDir);
            for (var i = 0; i < candidates.Count; i++)
            {
                using var bitmap = reader.CropInput(luminance, candidates[i]).ToGray8Bitmap();
                using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
                using var stream = File.Create(Path.Combine(debugDir, $"badge_{i + 1}.png"));
                data.SaveTo(stream);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible d'écrire les recadrages de debug du badge.");
        }
    }
}
