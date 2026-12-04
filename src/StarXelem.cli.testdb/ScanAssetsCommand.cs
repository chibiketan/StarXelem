using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.Extensions.Logging;

using StarBreaker.Common;
using StarBreaker.DataCore;
using StarBreaker.DataCoreGenerated;
using StarBreaker.P4k;

using StarXelem.Services;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Extrait du <c>Data.p4k</c> les ressources du jeu utilisées par la reconnaissance du badge de signature : l'icône
/// vectorielle de l'épingle (gabarit du détecteur) et le fichier de polices (pour l'entraînement du lecteur), avec leur
/// empreinte SHA-256, ainsi que la police du badge pour chaque constructeur de vaisseau, lue dans le DataCore. Le tout
/// est décrit dans <c>scan-assets.json</c> ; après une mise à jour du jeu, le comparer dit s'il faut ré-entraîner.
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

    private const string DataCorePath = @"Data\Game2.dcb";

    /// <summary>
    /// Canevas par défaut des champs texte (<c>BuildingBlocks_WidgetTextField</c>), <c>TextFieldWidgetStandard</c> :
    /// le lien n'existe que dans l'exécutable du jeu (aucun enregistrement ne le référence).
    /// </summary>
    private const string TextFieldCanvasId = "ed45b6af-31ab-4726-893b-bea64fb91a49";

    /// <summary>Tag du style de texte Heading1, celui du texte du badge (<c>card_LabelScanElement1</c> à 3).</summary>
    private const string Heading1TagName = "textstyle-heading1";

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

        var badgeFonts = await ReadBadgeFontsAsync(p4k).ConfigureAwait(false);
        if (badgeFonts is null)
        {
            return 1;
        }

        foreach (var font in badgeFonts)
        {
            Console.WriteLine($"Police du badge {font.Export} (échelle {font.ScaleModifier}) : {string.Join(", ", font.Manufacturers)}");
        }

        var manifest = new { channel, p4k = p4kPath, extractedAt = DateTimeOffset.Now, files, badgeFonts };
        var manifestPath = Path.Combine(output, "scan-assets.json");
        var jsonOptions = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, jsonOptions)).ConfigureAwait(false);
        Console.WriteLine($"Empreintes : {manifestPath}");
        return 0;
    }

    /// <summary>
    /// Police du texte du badge pour chaque constructeur ayant un style de HUD : entrée Heading1 du canevas
    /// <c>TextFieldWidgetStandard</c>, propre à la marque (<c>brandStyles</c>) ou, à défaut, celle par défaut.
    /// La lentille du joueur hérite du style du vaisseau (<c>SCItemManufacturer.BuildingBlocksStyle</c>).
    /// </summary>
    /// <param name="p4k">Archive du jeu.</param>
    /// <returns>Une entrée par police (nom d'export dans <c>fonts_en.swf</c>), ou <c>null</c> en cas d'échec.</returns>
    private static async Task<List<BadgeFont>?> ReadBadgeFontsAsync(P4kFile p4k)
    {
        var entry = p4k.Entries.FirstOrDefault(e => e.Name.Equals(DataCorePath, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            Console.Error.WriteLine($"Ressource introuvable dans le p4k : {DataCorePath}");
            return null;
        }

        using var memory = new MemoryStream();
        await using (var stream = p4k.OpenStream(entry))
        {
            await stream.CopyToAsync(memory).ConfigureAwait(false);
        }

        memory.Position = 0;
        var database = new DataCoreDatabase(memory);
        var forge = new DataForge<DataCoreTypedRecord>(new DataCoreBinaryGenerated(database));
        var previousDepth = DataCoreBinaryGenerated.s_maxRecursiveLoad;
        try
        {
            // Un niveau d'enregistrements référencés suffit : styles de marque, fiches de police et tags.
            DataCoreBinaryGenerated.s_maxRecursiveLoad = 1;
            var canvasIndex = Array.FindIndex(database.RecordDefinitions, r => r.Id.ToString() == TextFieldCanvasId);
            if (canvasIndex < 0 || forge.GetFromRecord(database.RecordDefinitions[canvasIndex]).Data is not BuildingBlocks_Canvas canvas)
            {
                Console.Error.WriteLine($"Canevas TextFieldWidgetStandard ({TextFieldCanvasId}) introuvable dans le DataCore.");
                return null;
            }

            var defaultFont = FindHeading1Font(canvas.defaultStyles?.entries);
            if (defaultFont is null)
            {
                Console.Error.WriteLine("Police Heading1 par défaut introuvable dans TextFieldWidgetStandard.");
                return null;
            }

            var brandFonts = new Dictionary<CigGuid, BuildingBlocks_FontStyle>();
            foreach (var brand in canvas.brandStyles ?? [])
            {
                var font = brand.brandIdentifier is null ? null : FindHeading1Font(brand.entries);
                if (font is not null)
                {
                    brandFonts[brand.brandIdentifier!.selfId] = font;
                }
            }

            // Constructeurs cités par un vaisseau ou un véhicule : les autres (boutiques, bornes) n'affichent pas le badge.
            var vehicleManufacturers = new HashSet<CigGuid>();
            foreach (var record in database.RecordDefinitions)
            {
                if (database.StructDefinitions[record.StructIndex].GetName(database) != nameof(EntityClassDefinition))
                {
                    continue;
                }

                var fileName = record.GetFileName(database);
                if (!fileName.Contains("/entities/spaceships/", StringComparison.OrdinalIgnoreCase)
                    && !fileName.Contains("/entities/groundvehicles/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (forge.GetFromRecord(record).Data is EntityClassDefinition entity
                    && entity.Components?.OfType<VehicleComponentParams>().FirstOrDefault()?.manufacturer is { } vehicleManufacturer)
                {
                    vehicleManufacturers.Add(vehicleManufacturer.selfId);
                }
            }

            var fonts = new Dictionary<string, BadgeFont>();
            foreach (var record in database.RecordDefinitions)
            {
                if (database.StructDefinitions[record.StructIndex].GetName(database) != nameof(SCItemManufacturer)
                    || !vehicleManufacturers.Contains(record.Id)
                    || forge.GetFromRecord(record).Data is not SCItemManufacturer manufacturer)
                {
                    continue;
                }

                if (manufacturer.BuildingBlocksStyle is not { } style)
                {
                    // La lentille garderait alors son style par défaut (sc_lens), non couvert ici.
                    Console.WriteLine($"Constructeur de vaisseau sans style de HUD, ignoré : {record.GetName(database)}");
                    continue;
                }

                var fontStyle = brandFonts.GetValueOrDefault(style.selfId) ?? defaultFont;
                var styleName = Path.GetFileNameWithoutExtension(database.GetRecord(style.selfId).GetFileName(database));
                var key = $"{fontStyle.font}|{fontStyle.scaleModifier}";
                if (!fonts.TryGetValue(key, out var badgeFont))
                {
                    badgeFont = new BadgeFont(fontStyle.font, fontStyle.paintFile, fontStyle.scaleModifier, fontStyle.topMarginModifier, fontStyle.leftMarginModifier, [], []);
                    fonts[key] = badgeFont;
                }

                var code = string.IsNullOrEmpty(manufacturer.Code) ? record.GetName(database) : manufacturer.Code;
                if (!badgeFont.Manufacturers.Contains(code))
                {
                    badgeFont.Manufacturers.Add(code);
                }

                if (!badgeFont.Styles.Contains(styleName))
                {
                    badgeFont.Styles.Add(styleName);
                }
            }

            foreach (var font in fonts.Values)
            {
                font.Manufacturers.Sort(StringComparer.Ordinal);
                font.Styles.Sort(StringComparer.Ordinal);
            }

            return [.. fonts.Values.OrderBy(f => f.Export, StringComparer.Ordinal)];
        }
        finally
        {
            DataCoreBinaryGenerated.s_maxRecursiveLoad = previousDepth;
        }
    }

    // Police de la première entrée de style ciblant le tag Heading1 (ou nommée « H1 ») qui pose une police.
    private static BuildingBlocks_FontStyle? FindHeading1Font(BuildingBlocks_StyleEntry[]? entries)
    {
        foreach (var entry in entries ?? [])
        {
            var isHeading1 = entry.name == "H1"
                || (entry.conditionsList ?? []).Any(list => (list.conditions ?? []).Any(c => TargetsHeading1(c)));
            if (!isHeading1)
            {
                continue;
            }

            var font = (entry.modifiers ?? []).OfType<BuildingBlocks_FieldModifierRecordRef>()
                .Select(m => (m.field as BuildingBlocks_FieldModifierRecordRefTypeFontStyleRecord)?.value)
                .FirstOrDefault(f => !string.IsNullOrEmpty(f?.font));
            if (font is not null)
            {
                return font;
            }
        }

        return null;
    }

    private static bool TargetsHeading1(BuildingBlocks_StyleSelectorConditionBase? condition)
    {
        return condition switch
        {
            BuildingBlocks_StyleSelectorConditionTag c => IsHeading1(c.tag),
            BuildingBlocks_StyleSelectorConditionAllOfTag c => (c.tags ?? []).Any(IsHeading1),
            BuildingBlocks_StyleSelectorConditionAnyOfTag c => (c.tags ?? []).Any(IsHeading1),
            BuildingBlocks_StyleSelectorConditionAllOfCondition c => (c.conditions ?? []).Any(TargetsHeading1),
            BuildingBlocks_StyleSelectorConditionAnyOfCondition c => (c.conditions ?? []).Any(TargetsHeading1),
            _ => false,
        };
    }

    private static bool IsHeading1(Tag? tag)
    {
        return string.Equals(tag?.tagName, Heading1TagName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Police du badge et constructeurs qui l'utilisent.</summary>
    /// <param name="Export">Nom d'export de la police dans <c>fonts_en.swf</c> (ex. <c>$Billboard</c>).</param>
    /// <param name="PaintFile">Fichier <c>.slug</c> cité par la fiche (non livré, pour information).</param>
    /// <param name="ScaleModifier">Facteur d'échelle de la fiche de police.</param>
    /// <param name="TopMarginModifier">Décalage vertical de la fiche de police.</param>
    /// <param name="LeftMarginModifier">Décalage horizontal de la fiche de police.</param>
    /// <param name="Styles">Styles de HUD qui y mènent.</param>
    /// <param name="Manufacturers">Codes des constructeurs.</param>
    private sealed record BadgeFont(
        string Export,
        string PaintFile,
        float ScaleModifier,
        float TopMarginModifier,
        float LeftMarginModifier,
        List<string> Styles,
        List<string> Manufacturers);
}
