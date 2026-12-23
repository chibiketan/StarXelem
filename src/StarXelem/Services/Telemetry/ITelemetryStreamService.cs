using Sc.Game.Telemetry.V1;

namespace StarXelem.Services.Telemetry;

/// <summary>
/// Lecture du flux de télémétrie hébergé par le client Star Citizen (service gRPC local <c>GameTelemetryService</c>, version 5.0).
/// </summary>
public interface ITelemetryStreamService
{
    /// <summary>Adresse du service, affichée dans les messages d'information.</summary>
    string Address { get; }

    /// <summary>
    /// Ouvre une connexion au service et renvoie les trames au fil de leur arrivée.
    /// Lève <see cref="TelemetrySetupException"/> s'il manque un réglage, ou une autre exception si le service est injoignable,
    /// refuse la phrase secrète ou interrompt le flux ; la connexion est fermée à la fin de l'énumération.
    /// </summary>
    IAsyncEnumerable<TelemetryStreamResponse> ReadFramesAsync(CancellationToken cancellationToken);
}
