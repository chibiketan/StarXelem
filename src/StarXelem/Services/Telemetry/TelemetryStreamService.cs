using System.Runtime.CompilerServices;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using Sc.Game.Telemetry.V1;

namespace StarXelem.Services.Telemetry;

/// <summary>
/// Client du service de télémétrie local : HTTP/2 sans TLS sur <c>127.0.0.1:2942</c>. Depuis la 5.0, le jeu exige la phrase
/// secrète du joueur dans l'en-tête <c>authorization</c> ; elle est relue dans le profil du jeu à chaque connexion.
/// </summary>
public class TelemetryStreamService : ITelemetryStreamService
{
    private const string ServiceAddress = "http://127.0.0.1:2942";
    private readonly IGameTelemetryProfileService _profileService;
    private readonly ILogger<TelemetryStreamService> _logger;

    public TelemetryStreamService(IGameTelemetryProfileService profileService, ILogger<TelemetryStreamService> logger)
    {
        _profileService = profileService;
        _logger = logger;
    }

    public string Address => "127.0.0.1:2942";

    public async IAsyncEnumerable<TelemetryStreamResponse> ReadFramesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var headers = CreateHeaders(_profileService.Read());

        // Un canal par connexion : il est libéré à la fermeture de l'overlay ou avant chaque nouvelle tentative.
        using var channel = GrpcChannel.ForAddress(ServiceAddress, new GrpcChannelOptions
        {
            HttpHandler = new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(5),
                EnableMultipleHttp2Connections = false,
                // La phrase secrète ne doit jamais passer par un proxy du système.
                UseProxy = false,
            },
        });
        var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
        using var call = client.TelemetryStream(new TelemetryStreamRequest(), headers, cancellationToken: cancellationToken);
        _logger.LogInformation("Flux de télémétrie demandé à {Address}", ServiceAddress);

        while (await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
        {
            yield return call.ResponseStream.Current;
        }

        // Fin normale du flux côté serveur : traitée comme une coupure par l'appelant.
        _logger.LogInformation("Flux de télémétrie terminé par le jeu");
    }

    private static Metadata CreateHeaders(GameTelemetryProfile profile)
    {
        if (profile.ChannelName is null)
            throw new TelemetrySetupException("Aucun Data.p4k n'est sélectionné dans StarXelem : choisissez celui du jeu que vous lancez.");

        if (profile.Passphrase is null)
        {
            throw new TelemetrySetupException($"Aucune phrase secrète dans le profil du jeu ({profile.ChannelName}). "
                + "Dans Star Citizen, activez « Game Telemetry » dans les options du menu pause : le jeu crée alors la phrase.");
        }

        return new Metadata { { "authorization", $"Bearer {profile.Passphrase}" } };
    }
}
