namespace StarXelem.Services.Telemetry;

/// <summary>
/// Réglages de télémétrie lus dans le profil du jeu. Volontairement une classe et non un <c>record</c> :
/// <see cref="object.ToString"/> ne doit pas pouvoir écrire la phrase secrète dans un journal.
/// </summary>
public sealed class GameTelemetryProfile
{
    /// <summary>Canal du jeu (LIVE, PTU…), ou <c>null</c> si aucun Data.p4k n'est sélectionné.</summary>
    public string? ChannelName { get; init; }

    /// <summary>Option « Game Telemetry » du menu pause.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>Phrase secrète à présenter au service, ou <c>null</c> si elle est absente ou inutilisable. Ne jamais l'afficher ni la journaliser.</summary>
    public string? Passphrase { get; init; }
}
