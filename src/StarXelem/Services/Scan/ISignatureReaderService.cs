using StarXelem.Models;

namespace StarXelem.Services.Scan;

/// <summary>Lecture de la signature radar affichée par le badge du HUD sur une capture d'écran.</summary>
public interface ISignatureReaderService
{
    /// <summary>true si la lecture est possible (modèle chargé, ressources du jeu lues).</summary>
    bool IsAvailable { get; }

    /// <summary>Raison lisible de l'indisponibilité (Data.p4k pas encore chargé, etc.), null si disponible.</summary>
    string? UnavailableReason { get; }

    /// <summary>Levé quand <see cref="IsAvailable"/> ou <see cref="UnavailableReason"/> change, sur un thread quelconque.</summary>
    event EventHandler? AvailabilityChanged;

    /// <summary>Valeurs lues sur la capture, la plus sûre en premier ; liste vide si aucun badge n'est lisible.</summary>
    Task<IReadOnlyList<SignatureCandidate>> FindSignatureCandidatesAsync(CapturedFrame frame, CancellationToken ct = default);
}
