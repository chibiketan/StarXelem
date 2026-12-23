using Avalonia;
using StarXelem.Models;

namespace StarXelem.Services.Scan;

public interface IScreenCaptureService
{
    /// <summary>Capture la zone client de la fenêtre Star Citizen ; à défaut, le moniteur sous le curseur. Null si rien n'est capturable.</summary>
    Task<CapturedFrame?> CaptureGameWindowAsync(CancellationToken ct = default);

    /// <summary>Capture une partie de la fenêtre Star Citizen ; null si le jeu n'est pas lancé ou si sa fenêtre est réduite.</summary>
    /// <param name="region">Partie à capturer, dans la zone client dont la taille est donnée.</param>
    Task<GameRegionCapture?> CaptureGameRegionAsync(Func<PixelSize, PixelRect> region, CancellationToken ct = default);
}
