using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Avalonia;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Telemetry;

/// <summary>
/// Lit <c>USER\Client\0\Profiles\default\attributes.xml</c>, où le jeu (5.0) enregistre ses options de télémétrie.
/// Le fichier est seulement lu, et ouvert en partage car le jeu le réécrit.
/// </summary>
public class GameTelemetryProfileService : IGameTelemetryProfileService
{
    private const string EnabledAttribute = "GameTelemetryEnabled";
    private const string PassphraseAttribute = "GameTelemetryPassphrase";
    private const int MaxPassphraseLength = 128;

    private static readonly string ProfilePath = Path.Combine("USER", "Client", "0", "Profiles", "default", "attributes.xml");

    private readonly IP4kService _p4kService;
    private readonly ILogger<GameTelemetryProfileService> _logger;

    public GameTelemetryProfileService(IP4kService p4kService, ILogger<GameTelemetryProfileService> logger)
    {
        _p4kService = p4kService;
        _logger = logger;
    }

    public GameTelemetryProfile Read()
    {
        var installation = _p4kService.SelectedP4KFile;
        var gameFolder = Path.GetDirectoryName(installation?.Path);
        if (installation is null || string.IsNullOrEmpty(gameFolder))
            return new GameTelemetryProfile();

        var attributes = ReadAttributes(Path.Combine(gameFolder, ProfilePath));
        var passphrase = attributes.GetValueOrDefault(PassphraseAttribute);
        return new GameTelemetryProfile
        {
            ChannelName = installation.ChannelName,
            IsEnabled = attributes.GetValueOrDefault(EnabledAttribute) == "1",
            Passphrase = IsUsable(passphrase) ? passphrase : null,
        };
    }

    public PixelSize? ReadRenderSize()
    {
        var gameFolder = Path.GetDirectoryName(_p4kService.SelectedP4KFile?.Path);
        if (string.IsNullOrEmpty(gameFolder))
            return null;

        var attributes = ReadAttributes(Path.Combine(gameFolder, ProfilePath));
        return int.TryParse(attributes.GetValueOrDefault("Width"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)
            && int.TryParse(attributes.GetValueOrDefault("Height"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)
            ? new PixelSize(width, height)
            : null;
    }

    private Dictionary<string, string> ReadAttributes(string path)
    {
        var attributes = new Dictionary<string, string>();
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            foreach (var element in XDocument.Load(stream).Descendants("Attr"))
            {
                if ((string?)element.Attribute("name") is { } name && (string?)element.Attribute("value") is { } value)
                    attributes[name] = value;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            // Profil pas encore créé, ou en cours d'écriture par le jeu. Seul le type est noté : le message pourrait citer le contenu du fichier.
            _logger.LogInformation("Profil du jeu non lu ({Path}) : {Error}", path, ex.GetType().Name);
        }

        return attributes;
    }

    /// <summary>Mêmes règles que le jeu : 1 à 128 caractères ASCII imprimables, sans espace au début ni à la fin.</summary>
    private static bool IsUsable(string? passphrase)
    {
        return passphrase is { Length: > 0 and <= MaxPassphraseLength }
            && passphrase.All(c => c is >= ' ' and <= '~')
            && passphrase[0] != ' ' && passphrase[^1] != ' ';
    }
}
