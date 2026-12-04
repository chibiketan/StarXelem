using System.Diagnostics;
using System.Globalization;

using SkiaSharp;

using StarXelem.Services.Scan;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Banc de la nouvelle chaîne de lecture : détecteur d'épingle (<see cref="BadgeDetector"/>) puis lecteur ONNX
/// (<see cref="BadgeReader"/>) sur des captures, à leur résolution d'origine et en variantes réduites. La valeur lue
/// est comparée aux <c>expected.txt</c> des dossiers (même convention que <c>scan-image</c>).
/// Usage : <c>scan-read &lt;image|dossier&gt;… [--svg &lt;icône&gt;] [--height 2160,1440,1080] [--dump &lt;dossier&gt;] [--model &lt;onnx&gt;]</c>.
/// </summary>
/// <remarks>
/// <c>--dump</c> écrit les recadrages envoyés au modèle (PNG 8 bits) pour les comparer à ceux de la chaîne
/// d'entraînement. <c>--model</c> lit un modèle (et le <c>.json</c> voisin) au lieu du modèle embarqué.
/// </remarks>
public static class ScanReadCommand
{
    private const string DefaultSvg = @"private\scan-assets\PU_mobiapp_icon_current_location.svg";

    /// <summary>
    /// Exécute la commande.
    /// </summary>
    /// <param name="args">Arguments après le nom de la commande.</param>
    /// <returns>Code de sortie du processus.</returns>
    public static int Run(string[] args)
    {
        var svgPath = DefaultSvg;
        string? dumpDir = null;
        string? modelPath = null;
        var heights = new List<int>();
        var paths = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--svg" when i + 1 < args.Length:
                    svgPath = args[++i];
                    break;
                case "--height" when i + 1 < args.Length:
                    heights.AddRange(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
                    break;
                case "--dump" when i + 1 < args.Length:
                    dumpDir = args[++i];
                    break;
                case "--model" when i + 1 < args.Length:
                    modelPath = args[++i];
                    break;
                default:
                    paths.Add(args[i]);
                    break;
            }
        }

        var files = paths
            .SelectMany(p => Directory.Exists(p)
                ? Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories).Where(IsImage)
                : [p])
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0 || !File.Exists(svgPath))
        {
            Console.Error.WriteLine("Usage : scan-read <image|dossier>… [--svg <icône>] [--height 2160,1440,1080] [--dump <dossier>] [--model <onnx>]");
            Console.Error.WriteLine($"Icône de l'épingle : {svgPath} (à extraire avec scan-assets).");
            return 2;
        }

        var expected = LoadExpectedValues(files);
        var detector = new BadgeDetector(File.ReadAllText(svgPath));
        using var reader = modelPath is null
            ? BadgeReader.LoadEmbedded()
            : new BadgeReader(File.ReadAllBytes(modelPath), BadgeReaderMetadata.Parse(File.ReadAllText(Path.ChangeExtension(modelPath, ".json"))));
        var badgeFonts = reader.Metadata.GameAssets.BadgeFonts;
        Console.WriteLine($"Modèle entraîné le {reader.Metadata.TrainedAt} (polices sha256 {reader.Metadata.GameAssets.Font.Sha256[..16]}…, "
            + $"{(badgeFonts is null ? "police MISC seule" : $"{badgeFonts.Count} polices de badge")}, entrée {reader.Metadata.Input.Width} × {reader.Metadata.Input.Height})");
        if (dumpDir is not null)
        {
            Directory.CreateDirectory(dumpDir);
        }

        // Préchauffage : compilation JIT et première exécution du modèle.
        using (var warmup = LoadCapture(files[0]))
        {
            var plane = ScanPlane.FromLuminance(warmup);
            reader.Read(plane, detector.Detect(plane));
        }

        if (heights.Count == 0)
        {
            heights.Add(0);
        }

        foreach (var height in heights)
        {
            RunVariant(detector, reader, files, expected, height, dumpDir);
        }

        return 0;
    }

    private static void RunVariant(BadgeDetector detector, BadgeReader reader, List<string> files, Dictionary<string, int> expected, int height, string? dumpDir)
    {
        var label = height == 0 ? "origine" : $"{height}p";
        var detectTimes = new List<double>();
        var readTimes = new List<double>();
        var correct = 0;
        var total = 0;
        foreach (var file in files)
        {
            using var capture = LoadCapture(file);
            var full = ScanPlane.FromLuminance(capture);
            var plane = height == 0 || height == full.Height
                ? full
                : full.Resize((int)Math.Round(full.Width * (double)height / full.Height), height, ScanResampleFilter.Triangle);

            var watch = Stopwatch.StartNew();
            var candidates = detector.Detect(plane);
            detectTimes.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            var readings = reader.Read(plane, candidates);
            readTimes.Add(watch.Elapsed.TotalMilliseconds);
            var best = readings.Where(r => r.Value is not null).MaxBy(r => r.Confidence);

            var name = Path.GetFileName(file);
            var line = $"{label} {name}: ";
            line += best is null ? "rien lu" : $"{best.Text} ({best.Confidence:F2}, candidat {readings.ToList().IndexOf(best) + 1})";
            if (expected.TryGetValue(Path.GetFullPath(file), out var value))
            {
                total++;
                var ok = best?.Value == value;
                correct += ok ? 1 : 0;
                line += ok ? "  OK" : $"  ÉCHEC (attendu {value.ToString("N0", CultureInfo.InvariantCulture)} ; lectures : "
                    + string.Join(" | ", readings.Select(r => $"{(r.Text.Length == 0 ? "∅" : r.Text)} {r.Confidence:F2}")) + ")";
            }

            Console.WriteLine(line);
            if (dumpDir is not null)
            {
                for (var i = 0; i < candidates.Count; i++)
                {
                    SaveCrop(reader.CropInput(plane, candidates[i]), Path.Combine(dumpDir, $"{plane.Height}_{Path.GetFileNameWithoutExtension(file)}_{i + 1}.png"));
                }
            }
        }

        Console.WriteLine($"== {label} : {correct}/{total} lus justes ; détection {detectTimes.Average():F0} ms, lecture des 5 candidats {readTimes.Average():F1} ms "
            + $"(pire {readTimes.Max():F1} ms) en moyenne");
    }

    private static void SaveCrop(ScanPlane crop, string path)
    {
        using var bitmap = new SKBitmap(crop.Width, crop.Height, SKColorType.Gray8, SKAlphaType.Opaque);
        var bytes = new byte[crop.Width * crop.Height];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)Math.Clamp(Math.Floor(crop.Pixels[i] + 0.5), 0, 255);
        }

        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bitmap.GetPixels(), bytes.Length);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }

    // Valeurs attendues lues dans les expected.txt de chaque dossier (même convention que scan-image).
    private static Dictionary<string, int> LoadExpectedValues(List<string> files)
    {
        var expected = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in files.GroupBy(f => Path.GetDirectoryName(Path.GetFullPath(f)) ?? string.Empty))
        {
            var expectedFile = Path.Combine(group.Key, "expected.txt");
            if (!File.Exists(expectedFile))
            {
                continue;
            }

            var values = File.ReadAllText(expectedFile).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
            var ordered = group.OrderBy(f => f).ToList();
            for (var i = 0; i < Math.Min(values.Count, ordered.Count); i++)
            {
                expected[Path.GetFullPath(ordered[i])] = values[i];
            }
        }

        return expected;
    }

    private static SKBitmap LoadCapture(string path)
    {
        // Le décodeur peut renvoyer un autre format que BGRA8888 (JPEG) : on normalise comme la capture GDI.
        using var decoded = SKBitmap.Decode(path) ?? throw new InvalidDataException($"Image illisible : {path}");
        return decoded.ColorType == SKColorType.Bgra8888 && decoded.AlphaType == SKAlphaType.Opaque
            ? decoded.Copy()
            : decoded.Copy(SKColorType.Bgra8888);
    }

    private static bool IsImage(string path)
    {
        return path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase);
    }
}
