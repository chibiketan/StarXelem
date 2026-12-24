using System.Globalization;
using Avalonia;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using StarXelem.Models;
using StarXelem.Services.Scan;
using StarXelem.Services.Telemetry;

namespace StarXelem.Services.Position.Screen;

public sealed class ScreenPositionService : IScreenPositionService
{
    private const string SettingEnabled = "MapScreenReadEnabled";
    private const string SettingInterval = "MapScreenReadInterval";
    private const int DefaultInterval = 1;

    /// <summary>Distances au centre de la planète acceptées, en mètres : au-delà, la ligne a été mal lue.</summary>
    private const double MinDistanceToCenter = 950_000;

    /// <summary>Déplacement plausible entre deux lectures : au-delà, une deuxième lecture doit confirmer la première.</summary>
    private const double MaxSpeed = 2_000;
    private const double JumpTolerance = 500;

    private static readonly TimeSpan RenderSizeAge = TimeSpan.FromSeconds(10);

    private readonly IScreenCaptureService _capture;
    private readonly IGameTelemetryProfileService _profile;
    private readonly IPlayerPositionService _position;
    private readonly ISettingsService _settings;
    private readonly ILogger<ScreenPositionService> _logger;
    private readonly TimeProvider _time;
    private readonly Lazy<DisplayInfoReader> _reader = new(() => new DisplayInfoReader());

    private CancellationTokenSource? _cts;

    /// <summary>Boucle de lecture en cours, ou qui finit de s'arrêter : la suivante l'attend, pour que deux lectures ne se croisent jamais.</summary>
    private Task _loop = Task.CompletedTask;

    /// <summary>Échelle de la dernière lecture réussie, essayée en premier.</summary>
    private Vector? _lastScale;
    private (DisplayInfoReading Reading, long At)? _accepted;
    private (DisplayInfoReading Reading, long At)? _pending;
    private long _lastSuccessAt;

    /// <summary>Résolution réglée dans le jeu, relue de temps en temps seulement.</summary>
    private (PixelSize? Size, long At)? _renderSize;

    public ScreenPositionService(IScreenCaptureService capture, IGameTelemetryProfileService profile, IPlayerPositionService position, ISettingsService settings,
        ILogger<ScreenPositionService> logger, TimeProvider? time = null)
    {
        _capture = capture;
        _profile = profile;
        _position = position;
        _settings = settings;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public bool IsEnabled { get; private set; }

    public TimeSpan Interval { get; private set; } = TimeSpan.FromSeconds(DefaultInterval);

    public ScreenReadStatus Status { get; private set; }

    public PixelRect? ReadArea { get; private set; }

    public event EventHandler? StateChanged;

    public async Task StartAsync()
    {
        try
        {
            if (int.TryParse(await _settings.GetAsync(SettingInterval), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                && IScreenPositionService.IntervalChoices.Contains(seconds))
            {
                Interval = TimeSpan.FromSeconds(seconds);
            }
            IsEnabled = AppConfig.MapReadScreen || await _settings.GetAsync(SettingEnabled) == "1";
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Réglages de la lecture de la position à l'écran non relus");
        }
        Restart();
    }

    public async Task SetEnabledAsync(bool isEnabled)
    {
        IsEnabled = isEnabled;
        Restart();
        await SaveAsync(SettingEnabled, isEnabled ? "1" : "0");
    }

    public async Task SetIntervalAsync(int seconds)
    {
        if (!IScreenPositionService.IntervalChoices.Contains(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }
        Interval = TimeSpan.FromSeconds(seconds);
        Restart();
        await SaveAsync(SettingInterval, seconds.ToString(CultureInfo.InvariantCulture));
    }

    private async Task SaveAsync(string key, string value)
    {
        try
        {
            await _settings.SetAsync(key, value);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Réglage {Key} non enregistré", key);
        }
    }

    private void Restart()
    {
        _cts?.Cancel();
        _cts = null;
        if (IsEnabled)
        {
            _lastSuccessAt = _time.GetTimestamp();
            Status = ScreenReadStatus.Reading;
            _cts = new CancellationTokenSource();
            var (token, interval, previous) = (_cts.Token, Interval, _loop);
            _loop = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                await RunAsync(interval, token).ConfigureAwait(false);
            }, CancellationToken.None);
        }
        else
        {
            Status = ScreenReadStatus.Off;
            ReadArea = null;
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunAsync(TimeSpan interval, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await ReadOnceAsync(token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _logger.LogError(e, "Lecture de la position à l'écran impossible");
                }
                await Task.Delay(interval, _time, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Une capture, une lecture ; publie la position si elle est plausible.</summary>
    internal async Task ReadOnceAsync(CancellationToken token)
    {
        if (_renderSize is not { } known || _time.GetElapsedTime(known.At) >= RenderSizeAge)
        {
            _renderSize = known = (_profile.ReadRenderSize(), _time.GetTimestamp());
        }
        var renderSize = known.Size;
        var pcUtc = DateTime.UtcNow;
        using var region = await _capture.CaptureGameRegionAsync(client => Region(client, renderSize), token).ConfigureAwait(false);
        if (token.IsCancellationRequested)
        {
            return;
        }
        if (region is null)
        {
            // le délai de « illisible » ne court pas tant que le jeu n'est pas là
            _lastSuccessAt = _time.GetTimestamp();
            ReadArea = null;
            SetStatus(ScreenReadStatus.GameNotFound);
            return;
        }

        var (reading, area) = Read(region, renderSize);
        if (token.IsCancellationRequested)
        {
            // arrêtée pendant la lecture : ne rien publier après coup
            return;
        }
        ReadArea = area;
        if (reading is not null && IsPlausible(reading))
        {
            _lastSuccessAt = _time.GetTimestamp();
            _position.Publish(reading.X, reading.Y, reading.Z, pcUtc);
            SetStatus(ScreenReadStatus.Reading);
        }
        else
        {
            SetStatus(_time.GetElapsedTime(_lastSuccessAt) > IScreenPositionService.UnreadableAfter ? ScreenReadStatus.Unreadable : ScreenReadStatus.Reading);
        }
    }

    /// <summary>
    /// Agrandissements possibles de l'image du jeu dans sa fenêtre. Le texte a une taille fixe en pixels du rendu : un jeu réglé en
    /// 1920 × 1080 et étiré sur un écran 4K donne un texte deux fois plus gros.
    /// </summary>
    internal static IReadOnlyList<Vector> Scales(PixelSize client, PixelSize? render)
    {
        var none = new Vector(1, 1);
        if (render is not { Width: > 0, Height: > 0 } size)
        {
            return [none];
        }
        var scale = new Vector((double)client.Width / size.Width, (double)client.Height / size.Height);
        return Math.Abs(scale.X - 1) < 0.01 && Math.Abs(scale.Y - 1) < 0.01 ? [none] : [scale, none];
    }

    /// <summary>Coin en haut à droite de la fenêtre, assez grand pour toutes les échelles essayées.</summary>
    private static PixelRect Region(PixelSize client, PixelSize? render)
    {
        var scales = Scales(client, render);
        var width = Math.Min(client.Width, (int)Math.Ceiling(scales.Max(s => s.X) * DisplayInfoReader.Width));
        var height = Math.Min(client.Height, (int)Math.Ceiling(scales.Max(s => s.Y) * DisplayInfoReader.Height));
        return new PixelRect(client.Width - width, 0, width, height);
    }

    /// <returns>Lecture, ou null si le texte est illisible, et zone de l'écran à dégager.</returns>
    private (DisplayInfoReading? Reading, PixelRect Area) Read(GameRegionCapture region, PixelSize? renderSize)
    {
        var scales = Scales(region.ClientSize, renderSize).ToList();
        if (_lastScale is { } last && scales.Remove(last))
        {
            scales.Insert(0, last);
        }
        foreach (var scale in scales)
        {
            if (_reader.Value.Read(ToGray(region.Bitmap, scale)) is { } reading)
            {
                _lastScale = scale;
                return (reading, Area(region, scale));
            }
        }
        // sans lecture, la zone à dégager est celle de l'échelle la plus probable
        return (null, Area(region, scales[0]));
    }

    private static PixelRect Area(GameRegionCapture region, Vector scale)
    {
        var width = Math.Min(region.ScreenArea.Width, (int)Math.Round(scale.X * DisplayInfoReader.Width));
        var height = Math.Min(region.ScreenArea.Height, (int)Math.Round(scale.Y * DisplayInfoReader.Height));
        return new PixelRect(region.ScreenArea.Right - width, region.ScreenArea.Y, width, height);
    }

    /// <summary>Coin en haut à droite de la capture, ramené à la taille du rendu, en niveaux de gris.</summary>
    internal static float[] ToGray(SKBitmap bitmap, Vector scale)
    {
        const int w = DisplayInfoReader.Width, h = DisplayInfoReader.Height;
        using var target = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(target))
        using (var image = SKImage.FromBitmap(bitmap))
        {
            canvas.Clear(SKColors.Black);
            var source = SKRect.Create((float)(bitmap.Width - w * scale.X), 0, (float)(w * scale.X), (float)(h * scale.Y));
            var isSameSize = scale.X == 1 && scale.Y == 1;
            canvas.DrawImage(image, source, SKRect.Create(w, h), new SKSamplingOptions(isSameSize ? SKFilterMode.Nearest : SKFilterMode.Linear));
        }
        var gray = new float[w * h];
        var pixels = target.GetPixelSpan();
        for (var i = 0; i < gray.Length; i++)
        {
            gray[i] = 0.114f * pixels[4 * i] + 0.587f * pixels[4 * i + 1] + 0.299f * pixels[4 * i + 2];
        }
        return gray;
    }

    /// <summary>
    /// Refuse une position loin du sol de Nyx I. Un saut impossible depuis la dernière lecture (chiffre mal lu, ou voyage quantique) n'est
    /// accepté qu'une fois confirmé par la lecture suivante.
    /// </summary>
    private bool IsPlausible(DisplayInfoReading reading)
    {
        var distance = Math.Sqrt(reading.X * reading.X + reading.Y * reading.Y + reading.Z * reading.Z);
        if (distance is < MinDistanceToCenter or > IPlayerPositionService.MaxDistanceToCenter)
        {
            return false;
        }
        var now = _time.GetTimestamp();
        if (_accepted is { } accepted && !IsNear(accepted) && !(_pending is { } pending && IsNear(pending)))
        {
            _pending = (reading, now);
            return false;
        }
        _accepted = (reading, now);
        _pending = null;
        return true;

        bool IsNear((DisplayInfoReading Reading, long At) other)
        {
            var (dx, dy, dz) = (reading.X - other.Reading.X, reading.Y - other.Reading.Y, reading.Z - other.Reading.Z);
            return Math.Sqrt(dx * dx + dy * dy + dz * dz) <= JumpTolerance + MaxSpeed * _time.GetElapsedTime(other.At, now).TotalSeconds;
        }
    }

    private void SetStatus(ScreenReadStatus status)
    {
        if (Status == status)
        {
            return;
        }
        Status = status;
        _logger.LogInformation("Lecture de la position à l'écran : {Status}", status);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts = null;
    }
}
