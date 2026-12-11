using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using StarXelem.Cli.TestDb.WindowsOcr;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Scan;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Banc du service de lecture (<see cref="ISignatureReaderService"/>) sur des fichiers image (captures du jeu) : affiche
/// les candidats lus. Par défaut, le service de l'application (<see cref="BadgeSignatureReaderService"/>) avec l'icône
/// de l'épingle lue dans le vrai <c>Data.p4k</c> ; <c>--windows-ocr</c> pour l'ancien OCR Windows, gardé dans le CLI. Sert de
/// jeu de non-régression : chaque capture ratée est à ajouter à <c>private/debug/</c> et à repasser ici.
/// Usage : <c>scan-image &lt;image|dossier&gt;… [--expect 19425,16900,…] [--p4k &lt;Data.p4k&gt;] [--windows-ocr [--learn]]</c>
/// (ou un <c>expected.txt</c> dans le dossier).
/// </summary>
public static class ScanImageCommand
{
    public static async Task<int> RunAsync(string[] args, ILoggerFactory loggerFactory)
    {
        var expected = new List<int>();
        var paths = new List<string>();
        string? p4kPath = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--expect" && i + 1 < args.Length)
            {
                expected.AddRange(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            }
            else if (args[i] == "--p4k" && i + 1 < args.Length)
            {
                p4kPath = args[++i];
            }
            else
            {
                paths.Add(args[i]);
            }
        }

        var windowsOcr = paths.Remove("--windows-ocr");
        var learn = paths.Remove("--learn");

        var files = paths
            .SelectMany(p => Directory.Exists(p)
                ? Directory.EnumerateFiles(p).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                : [p])
            .OrderBy(f => f)
            .ToList();

        // Sans --expect, un fichier expected.txt (valeurs séparées par des virgules, dans l'ordre alphabétique
        // des captures) placé dans le dossier sert de vérité terrain.
        if (expected.Count == 0 && paths.Count == 1 && Directory.Exists(paths[0]))
        {
            var expectedFile = Path.Combine(paths[0], "expected.txt");
            if (File.Exists(expectedFile))
            {
                expected.AddRange(File.ReadAllText(expectedFile).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse));
            }
        }

        if (files.Count == 0)
        {
            Console.Error.WriteLine("Usage : scan-image <image|dossier>… [--expect v1,v2,…] [--p4k <Data.p4k>] [--windows-ocr [--learn]]");
            return 2;
        }

        DigitGlyphStore? glyphStore = null;
        ISignatureReaderService ocr;
        if (windowsOcr)
        {
            // Base de glyphes figée (graine embarquée, ou STARXELEM_SCAN_GLYPHS) : le banc doit rester reproductible,
            // sauf avec --learn qui rejoue l'auto-apprentissage de l'application dans le fichier STARXELEM_SCAN_GLYPHS.
            glyphStore = new DigitGlyphStore(Environment.GetEnvironmentVariable("STARXELEM_SCAN_GLYPHS"), autoLearnEnabled: learn, loggerFactory.CreateLogger<DigitGlyphStore>());
            ocr = new WindowsSignatureOcrService(glyphStore, loggerFactory.CreateLogger<WindowsSignatureOcrService>());
            Console.WriteLine($"Base de glyphes : {glyphStore.Glyphs.Count} glyphes.");
        }
        else
        {
            var badgeReader = await OpenBadgeReaderAsync(p4kPath, loggerFactory);
            if (badgeReader is null)
            {
                return 3;
            }

            ocr = badgeReader;
        }

        if (!ocr.IsAvailable)
        {
            Console.Error.WriteLine($"Lecture indisponible : {ocr.UnavailableReason}");
            return 3;
        }

        var success = 0;
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            using var bitmap = SKBitmap.Decode(file);
            if (bitmap == null)
            {
                Console.WriteLine($"[{Path.GetFileName(file)}] image illisible");
                continue;
            }

            // Le décodeur peut renvoyer un autre format que BGRA8888 (JPEG) : on normalise comme la capture GDI.
            using var frameBitmap = bitmap.ColorType == SKColorType.Bgra8888 && bitmap.AlphaType == SKAlphaType.Opaque
                ? bitmap.Copy()
                : bitmap.Copy(SKColorType.Bgra8888);
            using var frame = new CapturedFrame(frameBitmap, 0, 0);

            var sw = Stopwatch.StartNew();
            var candidates = await ocr.FindSignatureCandidatesAsync(frame);
            sw.Stop();

            var best = candidates.FirstOrDefault();
            var expect = i < expected.Count ? expected[i] : (int?)null;
            var verdict = expect == null ? "" : best?.Value == expect ? "  ✓" : $"  ✗ (attendu {expect})";
            if (expect != null && best?.Value == expect) success++;

            Console.WriteLine($"[{Path.GetFileName(file)}] {bitmap.Width}x{bitmap.Height} {sw.ElapsedMilliseconds}ms → " +
                              (best == null ? "aucune lecture" : $"{best.Value} (confiance {best.Confidence:F2}, '{best.RawText}' à {best.ScreenBounds})") + verdict);
            foreach (var other in candidates.Skip(1))
            {
                var mark = expect != null && other.Value == expect ? "  ✓ (arbitrage possible)" : "";
                Console.WriteLine($"    autre : {other.Value} (confiance {other.Confidence:F2}, '{other.RawText}'){mark}");
            }
        }

        if (glyphStore is not null)
        {
            await glyphStore.FlushAsync();
            if (learn) Console.WriteLine($"Base de glyphes après apprentissage : {glyphStore.Glyphs.Count} glyphes.");
        }

        (ocr as IDisposable)?.Dispose();
        if (expected.Count > 0)
        {
            Console.WriteLine($"\n{success}/{expected.Count} corrects.");
            return success == expected.Count ? 0 : 1;
        }
        return 0;
    }

    // Même chemin que l'application : ouverture du Data.p4k, puis icône de l'épingle lue par le service à l'ouverture.
    private static async Task<BadgeSignatureReaderService?> OpenBadgeReaderAsync(string? p4kPath, ILoggerFactory loggerFactory)
    {
        var p4kService = new P4kService(loggerFactory.CreateLogger<P4kService>());
        if (p4kPath is null)
        {
            var locations = await p4kService.LoadDefaultP4kLocations();
            p4kPath = locations.FirstOrDefault(l => l.ChannelName.Equals("LIVE", StringComparison.OrdinalIgnoreCase))?.Path;
            if (p4kPath is null)
            {
                Console.Error.WriteLine("Installation LIVE introuvable : préciser --p4k <Data.p4k>.");
                return null;
            }
        }

        var service = new BadgeSignatureReaderService(p4kService, loggerFactory.CreateLogger<BadgeSignatureReaderService>());
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.AvailabilityChanged += (_, _) =>
        {
            if (service.IsAvailable)
            {
                ready.TrySetResult();
            }
        };

        var watch = Stopwatch.StartNew();
        Console.WriteLine($"Data.p4k : {p4kPath}");
        await p4kService.OpenP4k(p4kPath, new Progress<double>(), new Progress<double>());
        Console.WriteLine($"Data.p4k ouvert en {watch.ElapsedMilliseconds} ms ; état du lecteur : {service.UnavailableReason ?? "prêt"}.");
        watch.Restart();
        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            Console.Error.WriteLine($"Lecteur indisponible après 30 s : {service.UnavailableReason}");
            service.Dispose();
            return null;
        }

        Console.WriteLine($"Lecteur prêt {watch.ElapsedMilliseconds} ms après l'ouverture du Data.p4k.");
        return service;
    }
}
