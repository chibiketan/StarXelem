using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.Extensions.Logging;

using StarBreaker.P4k;

using StarXelem.Services;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Extrait du <c>Data.p4k</c> les ressources du jeu utilisées par la reconnaissance du badge de signature : l'icône
/// vectorielle de l'épingle (gabarit du détecteur) et le fichier de polices (police du badge, pour l'entraînement du
/// lecteur), avec leur empreinte SHA-256 dans <c>scan-assets.json</c>. Après une mise à jour du jeu, comparer les
/// empreintes dit s'il faut ré-entraîner.
/// Usage : <c>scan-assets &lt;dossier&gt; [--p4k &lt;Data.p4k&gt;] [--channel LIVE]</c>.
/// </summary>
public static class ScanAssetsCommand
{
    /// <summary>Chemins (dans le p4k) des ressources extraites. Les polices localisées (chinois, coréen, japonais) sont ailleurs.</summary>
    private static readonly string[] AssetPaths =
    [
        @"Data\UI\Textures\Vector\MobiGlas\Icons\PU_mobiapp_icon_current_location.svg",
        @"Data\UI\fonts\Shared\fonts_en.swf",
    ];

    /// <summary>
    /// Exécute la commande.
    /// </summary>
    /// <param name="args">Arguments après le nom de la commande.</param>
    /// <param name="loggerFactory">Fabrique de journaux.</param>
    /// <returns>Code de sortie du processus.</returns>
    public static async Task<int> RunAsync(string[] args, ILoggerFactory loggerFactory)
    {
        string? output = null;
        string? p4kPath = null;
        var channel = "LIVE";
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--p4k" when i + 1 < args.Length:
                    p4kPath = args[++i];
                    break;
                case "--channel" when i + 1 < args.Length:
                    channel = args[++i];
                    break;
                default:
                    output = args[i];
                    break;
            }
        }

        if (output is null)
        {
            Console.Error.WriteLine("Usage : scan-assets <dossier> [--p4k <Data.p4k>] [--channel LIVE]");
            return 2;
        }

        if (p4kPath is null)
        {
            var locations = await new P4kService(loggerFactory.CreateLogger<P4kService>()).LoadDefaultP4kLocations().ConfigureAwait(false);
            var location = locations.FirstOrDefault(l => l.ChannelName.Equals(channel, StringComparison.OrdinalIgnoreCase));
            if (location is null)
            {
                Console.Error.WriteLine($"Canal {channel} introuvable (disponibles : {string.Join(", ", locations.Select(l => l.ChannelName))}).");
                return 1;
            }

            p4kPath = location.Path;
        }
        else
        {
            channel = "Custom";
        }

        Console.WriteLine($"Data.p4k : {p4kPath}");
        var p4k = P4kFile.FromFile(p4kPath, null);
        Directory.CreateDirectory(output);
        var files = new List<object>();
        foreach (var assetPath in AssetPaths)
        {
            var entry = p4k.Entries.FirstOrDefault(e => e.Name.Equals(assetPath, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                Console.Error.WriteLine($"Ressource introuvable dans le p4k : {assetPath}");
                return 1;
            }

            var fileName = Path.GetFileName(entry.Name.Replace('\\', '/'));
            var destination = Path.Combine(output, fileName);
            byte[] content;
            await using (var stream = p4k.OpenStream(entry))
            using (var memory = new MemoryStream())
            {
                await stream.CopyToAsync(memory).ConfigureAwait(false);
                content = memory.ToArray();
            }

            await File.WriteAllBytesAsync(destination, content).ConfigureAwait(false);
            var hash = Convert.ToHexStringLower(SHA256.HashData(content));
            files.Add(new { name = fileName, p4kPath = entry.Name, size = content.Length, sha256 = hash });
            Console.WriteLine($"{entry.Name} -> {destination} ({content.Length} octets, sha256 {hash[..16]}…)");
        }

        var manifest = new { channel, p4k = p4kPath, extractedAt = DateTimeOffset.Now, files };
        var manifestPath = Path.Combine(output, "scan-assets.json");
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(false);
        Console.WriteLine($"Empreintes : {manifestPath}");
        return 0;
    }
}
