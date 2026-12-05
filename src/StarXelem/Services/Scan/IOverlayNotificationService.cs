using Avalonia;
using StarXelem.Data;
using StarXelem.Models;

namespace StarXelem.Services.Scan;

public interface IOverlayNotificationService
{
    /// <summary>Affiche l'overlay de résultat sous la position écran du candidat, pendant <see cref="Constants.ScanConstants.OverlayDurationMs"/>.</summary>
    Task ShowAsync(SignatureMatch match);

    /// <summary>Signature lue mais absente de la base : affiche la valeur et les signatures connues les plus proches, sous le candidat.</summary>
    Task ShowUnknownAsync(SignatureCandidate candidate, IReadOnlyList<MineralSignatureEntity> neighbours);

    /// <summary>Affiche un message seul (scan indisponible, aucun badge lisible) à une position écran donnée.</summary>
    Task ShowMessageAsync(string message, PixelPoint at);
}
