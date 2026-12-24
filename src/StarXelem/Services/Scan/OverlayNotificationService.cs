using System.Globalization;
using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using StarXelem.Constants;
using StarXelem.Data;
using StarXelem.Models;
using StarXelem.Services.Mining;
using StarXelem.ViewModels.Overlay;
using StarXelem.Views.Overlay;

namespace StarXelem.Services.Scan;

public class OverlayNotificationService : IOverlayNotificationService
{
    private readonly ILogger<OverlayNotificationService> _logger;
    private SignatureOverlayWindow? _currentWindow;
    private DispatcherTimer? _currentTimer;

    public OverlayNotificationService(ILogger<OverlayNotificationService> logger)
    {
        _logger = logger;
    }

    public Task ShowAsync(SignatureMatch match)
    {
        var items = match.Rows.Select(r => new SignatureOverlayItem($"{r.ClusterSize}×", MineralLabel(r))).ToList();
        // Minage à la main (FPS) ou au véhicule terrestre : la signature est générique par catégorie et ne distingue
        // pas le minéral exact. La légende le dit en toutes lettres, pour éviter toute confiance excessive.
        var categories = match.Rows
            .Select(r => CategoryLabel(r.MiningType))
            .OfType<string>()
            .Distinct()
            .ToList();
        var footer = categories.Count == 0 ? null : $"{string.Join(", ", categories)} : même signature pour tous";
        var viewModel = SignatureOverlayViewModel.ForMatch(FormatSignature(match.Candidate.Value), items, footer);
        return ShowInternalAsync(viewModel, Below(match.Candidate));
    }

    public Task ShowUnknownAsync(SignatureCandidate candidate, IReadOnlyList<MineralSignatureEntity> neighbours)
    {
        var items = neighbours
            .Select(n => new SignatureOverlayItem($"{n.ClusterSize}×", MineralLabel(n), FormatSignature(n.Signature)))
            .ToList();
        return ShowInternalAsync(SignatureOverlayViewModel.ForUnknown(FormatSignature(candidate.Value), items), Below(candidate));
    }

    public Task ShowMessageAsync(string message, PixelPoint at)
    {
        return ShowInternalAsync(SignatureOverlayViewModel.ForMessage(message), at);
    }

    // Même format que le badge du HUD (« 21,350 ») quelle que soit la langue de Windows : la valeur se compare d'un coup
    // d'œil à celle du jeu.
    private static string FormatSignature(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static PixelPoint Below(SignatureCandidate candidate) => new(candidate.ScreenBounds.X, candidate.ScreenBounds.Bottom + 4);

    /// <summary>Nom du minéral, suivi de la planète quand la signature ne vaut que là (« Savrilium (Ore) · Nyx I »).</summary>
    internal static string MineralLabel(MineralSignatureEntity row) => row.Planet.Length == 0 ? row.MineralName : $"{row.MineralName} · {row.Planet}";

    private static string? CategoryLabel(string miningType) => miningType switch
    {
        nameof(MiningKind.Fps) => "À la main",
        nameof(MiningKind.GroundVehicle) => "Véhicule terrestre",
        _ => null,
    };

    private async Task ShowInternalAsync(SignatureOverlayViewModel viewModel, PixelPoint position)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            CloseCurrent();

            var window = new SignatureOverlayWindow { DataContext = viewModel };
            // Taille réelle mesurée avant l'affichage : juste après Show(), la fenêtre a encore sa taille par défaut
            // (≈ 1905 × 992 sur un écran 4K à 150 %), et le recadrage ramenait toute popup demandée au-delà du milieu
            // de l'écran vers le centre. Placée avant Show(), elle n'apparaît pas non plus à sa position par défaut.
            window.Measure(Size.Infinity);
            window.Position = ClampToScreen(window, position, window.DesiredSize);
            window.Show();

            _currentWindow = window;
            _currentTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ScanConstants.OverlayDurationMs) };
            _currentTimer.Tick += (_, _) => CloseCurrent();
            _currentTimer.Start();
        });
    }

    private void CloseCurrent()
    {
        _currentTimer?.Stop();
        _currentTimer = null;

        if (_currentWindow != null)
        {
            try
            {
                _currentWindow.Close();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Erreur lors de la fermeture de l'overlay.");
            }
            _currentWindow = null;
        }
    }

    // Garde la fenêtre entière dans la zone de travail de l'écran visé. Les bornes de l'écran sont en pixels physiques,
    // la taille de la fenêtre en pixels indépendants : elle est convertie avec la mise à l'échelle de cet écran.
    private static PixelPoint ClampToScreen(Avalonia.Controls.Window window, PixelPoint desired, Size size)
    {
        var screen = window.Screens?.ScreenFromPoint(desired) ?? window.Screens?.Primary;
        if (screen == null) return desired;

        var bounds = screen.WorkingArea;
        var width = (int)Math.Ceiling(size.Width * screen.Scaling);
        var height = (int)Math.Ceiling(size.Height * screen.Scaling);

        var x = Math.Clamp(desired.X, bounds.X, Math.Max(bounds.X, bounds.Right - width));
        var y = Math.Clamp(desired.Y, bounds.Y, Math.Max(bounds.Y, bounds.Bottom - height));
        return new PixelPoint(x, y);
    }
}
