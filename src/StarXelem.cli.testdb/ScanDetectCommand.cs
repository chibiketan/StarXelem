using System.Diagnostics;
using System.Globalization;

using SkiaSharp;

using StarXelem.Services.Scan;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Banc du détecteur de badge (<see cref="BadgeDetector"/>) : cherche l'épingle dans des captures, à leur résolution
/// d'origine et en variantes réduites, et compare à une vérité terrain facultative.
/// Usage : <c>scan-detect &lt;image|dossier&gt;… [--svg &lt;icône&gt;] [--truth &lt;fichier&gt;] [--height 2160,1440,1080] [--export &lt;fichier.csv&gt;]</c>.
/// <c>--export</c> écrit les candidats détectés (avec valeur attendue et rang du vrai badge) : c'est l'ensemble de
/// test réel de la chaîne d'entraînement <c>tools/scan-model</c>.
/// </summary>
/// <remarks>
/// Fichier de vérité terrain : une ligne par capture, <c>nom_du_fichier x y largeur hauteur</c> (boîte du texte de la
/// signature, en pixels de la capture d'origine) ; lignes vides et commençant par <c>#</c> ignorées. Sans
/// <c>--truth</c>, un fichier <c>badges.txt</c> placé dans le dossier donné est lu (comme <c>expected.txt</c> pour
/// <c>scan-image</c>) ; les captures sans ligne sont détectées sans être notées. Une variante
/// réduite (<c>--height</c>) approxime une autre résolution : le jeu dessine sans doute le texte autrement quand il
/// tourne réellement dans cette résolution.
/// </remarks>
public static class ScanDetectCommand
{
    private const string DefaultSvg = @"private\scan-assets\PU_mobiapp_icon_current_location.svg";
    private const string TruthFileName = "badges.txt";

    /// <summary>
    /// Exécute la commande.
    /// </summary>
    /// <param name="args">Arguments après le nom de la commande.</param>
    /// <returns>Code de sortie du processus.</returns>
    public static int Run(string[] args)
    {
        var svgPath = DefaultSvg;
        string? truthPath = null;
        string? exportPath = null;
        var heights = new List<int>();
        var paths = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--svg" when i + 1 < args.Length:
                    svgPath = args[++i];
                    break;
                case "--truth" when i + 1 < args.Length:
                    truthPath = args[++i];
                    break;
                case "--height" when i + 1 < args.Length:
                    heights.AddRange(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
                    break;
                case "--export" when i + 1 < args.Length:
                    exportPath = args[++i];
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
            Console.Error.WriteLine("Usage : scan-detect <image|dossier>… [--svg <icône>] [--truth <fichier>] [--height 2160,1440,1080] [--export <fichier.csv>]");
            Console.Error.WriteLine($"Icône de l'épingle : {svgPath} (à extraire avec scan-assets).");
            return 2;
        }

        if (truthPath is null && paths.Count == 1 && File.Exists(Path.Combine(paths[0], TruthFileName)))
        {
            truthPath = Path.Combine(paths[0], TruthFileName);
        }

        if (truthPath is not null)
        {
            Console.WriteLine($"Vérité terrain : {truthPath}");
        }

        var truth = truthPath is null ? new Dictionary<string, (int X, int Y, int W, int H)>() : LoadTruth(truthPath);
        var detector = new BadgeDetector(File.ReadAllText(svgPath));

        // Préchauffage : la première détection paie la compilation JIT.
        using (var warmup = LoadCapture(files[0]))
        {
            detector.Detect(warmup);
        }

        if (heights.Count == 0)
        {
            heights.Add(0);
        }

        var export = exportPath is null ? null : new List<string> { "height;file;expected;truthRank;rank;centerX;centerY;pinHeight;score" };
        var expected = LoadExpectedValues(files);
        foreach (var height in heights)
        {
            RunVariant(detector, files, truth, height, expected, export);
        }

        if (exportPath is not null && export is not null)
        {
            File.WriteAllLines(exportPath, export);
            Console.WriteLine($"Candidats exportés : {exportPath} ({export.Count - 1} lignes)");
        }

        return 0;
    }

    // Valeurs attendues lues dans les expected.txt de chaque dossier (même convention que scan-image : valeurs
    // séparées par des virgules, dans l'ordre alphabétique des captures du dossier).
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

    private static void RunVariant(BadgeDetector detector, List<string> files, Dictionary<string, (int X, int Y, int W, int H)> truth, int height,
        Dictionary<string, int> expected, List<string>? export)
    {
        var label = height == 0 ? "origine" : $"{height}p";
        var ranks = new List<int?>();
        var times = new List<double>();
        var luminanceTimes = new List<double>();
        var truthRanks = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        var geometry = new List<(double Left, double Right, double MidY, double TextHeight)>();
        foreach (var file in files)
        {
            using var capture = LoadCapture(file);
            var luminanceWatch = Stopwatch.StartNew();
            var full = ScanPlane.FromLuminance(capture);
            luminanceWatch.Stop();
            luminanceTimes.Add(luminanceWatch.Elapsed.TotalMilliseconds);
            var scale = height == 0 ? 1.0 : (double)height / full.Height;
            var plane = height == 0 || height == full.Height
                ? full
                : full.Resize((int)Math.Round(full.Width * scale), height, ScanResampleFilter.Triangle);

            var stopwatch = Stopwatch.StartNew();
            var candidates = detector.Detect(plane);
            stopwatch.Stop();
            times.Add(stopwatch.Elapsed.TotalMilliseconds);

            var name = Path.GetFileName(file);
            var line = $"{label} {name}: {stopwatch.Elapsed.TotalMilliseconds,5:F0} ms";
            if (candidates.Count > 0)
            {
                var best = candidates[0];
                line += $"  meilleur {best.Score:F2} (épingle {best.MatchScore:F2}, texte {best.TextBonus:+0.00;-0.00}) @({best.CenterX:F0},{best.CenterY:F0}) P={best.PinHeight:F1}";
            }

            if (truth.TryGetValue(name, out var box))
            {
                var (tx, ty, tw, th) = (box.X * scale, box.Y * scale, box.W * scale, box.H * scale);
                int? rank = null;
                for (var i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    // Épingle attendue juste à gauche du texte, centrée sur sa hauteur.
                    if (c.CenterX > tx - 2.5 * th * 1.4 && c.CenterX < tx && Math.Abs(c.CenterY - (ty + th / 2)) < th)
                    {
                        rank = i + 1;
                        geometry.Add(((tx - c.CenterX) / c.PinHeight, (tx + tw - c.CenterX) / c.PinHeight, (ty + th / 2 - c.CenterY) / c.PinHeight, th / c.PinHeight));
                        break;
                    }
                }

                ranks.Add(rank);
                line += rank switch
                {
                    1 => "  rang 1",
                    null => "  ÉCHEC",
                    _ => $"  rang {rank} (vrai {candidates[rank.Value - 1].Score:F2})",
                };
                truthRanks[name] = rank;
            }

            Console.WriteLine(line);
            if (export is not null)
            {
                // Coordonnées dans l'image de la variante (capture réduite à « height » lignes le cas échéant).
                var value = expected.TryGetValue(Path.GetFullPath(file), out var v) ? v.ToString(CultureInfo.InvariantCulture) : string.Empty;
                var truthRank = truthRanks.TryGetValue(name, out var tr) && tr is not null ? tr.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
                for (var i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    export.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{plane.Height};{Path.GetFullPath(file)};{value};{truthRank};{i + 1};{c.CenterX:R};{c.CenterY:R};{c.PinHeight:R};{c.Score:R}"));
                }
            }
        }

        var summary = $"== {label} : détection {times.Average():F0} ms en moyenne, {times.Max():F0} ms au pire"
            + $" (+ luminance de la capture d'origine {luminanceTimes.Average():F0} ms)";
        if (ranks.Count > 0)
        {
            summary += $" ; rang 1 = {ranks.Count(r => r == 1)}/{ranks.Count}, top 5 = {ranks.Count(r => r is not null)}/{ranks.Count}";
        }

        Console.WriteLine(summary);
        if (geometry.Count > 0)
        {
            // Position du texte relative à l'épingle (en hauteurs d'épingle P) : sert à définir la zone de lecture.
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"   texte / épingle (P) : début {geometry.Min(g => g.Left):F2}…{geometry.Max(g => g.Left):F2}, fin {geometry.Min(g => g.Right):F2}…{geometry.Max(g => g.Right):F2}, "
                + $"décalage vertical {geometry.Min(g => g.MidY):F2}…{geometry.Max(g => g.MidY):F2}, hauteur {geometry.Min(g => g.TextHeight):F2}…{geometry.Max(g => g.TextHeight):F2}"));
        }
    }

    private static Dictionary<string, (int X, int Y, int W, int H)> LoadTruth(string path)
    {
        var truth = new Dictionary<string, (int, int, int, int)>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            truth[parts[0]] = (int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture),
                int.Parse(parts[3], CultureInfo.InvariantCulture), int.Parse(parts[4], CultureInfo.InvariantCulture));
        }

        return truth;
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
