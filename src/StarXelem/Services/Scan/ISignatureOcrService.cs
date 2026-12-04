using StarXelem.Models;

namespace StarXelem.Services.Scan;

public interface ISignatureOcrService
{
    /// <summary>true si la lecture est possible (moteur chargé, ressources du jeu lues).</summary>
    bool IsAvailable { get; }

    /// <summary>Raison lisible de l'indisponibilité (Data.p4k pas encore chargé, etc.), null si disponible.</summary>
    string? UnavailableReason { get; }

    /// <summary>Levé quand <see cref="IsAvailable"/> ou <see cref="UnavailableReason"/> change, sur un thread quelconque.</summary>
    event EventHandler? AvailabilityChanged;

    Task<IReadOnlyList<SignatureCandidate>> FindSignatureCandidatesAsync(CapturedFrame frame, CancellationToken ct = default);
}
