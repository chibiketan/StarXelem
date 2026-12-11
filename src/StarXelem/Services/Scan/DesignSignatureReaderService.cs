using StarXelem.Models;

namespace StarXelem.Services.Scan;

/// <summary>Implémentation inerte utilisée en mode design (Avalonia <c>Design.IsDesignMode</c>).</summary>
public class DesignSignatureReaderService : ISignatureReaderService
{
    public bool IsAvailable => false;
    public string? UnavailableReason => "Scan non disponible en mode design.";

    public event EventHandler? AvailabilityChanged
    {
        add { }
        remove { }
    }

    public Task<IReadOnlyList<SignatureCandidate>> FindSignatureCandidatesAsync(CapturedFrame frame, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<SignatureCandidate>>(Array.Empty<SignatureCandidate>());
}
