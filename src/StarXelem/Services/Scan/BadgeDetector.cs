using System.Numerics;

using SkiaSharp;

using StarXelem.Constants;

namespace StarXelem.Services.Scan;

/// <summary>
/// Localise le badge de signature radar par son icône d'épingle, à toute résolution : corrélation normalisée (NCC) de la
/// luminance avec le gabarit de l'épingle à plusieurs échelles (fractions de la hauteur d'écran), puis bonus quand des
/// chiffres sont présents à droite de l'épingle. Renvoie les meilleurs candidats, du plus probable au moins probable.
/// </summary>
/// <remarks>
/// Portage du prototype validé le 2026-12-04 (22/22 au rang 1 en 2160p, 1440p et 1080p réduits).
/// Le badge est ancré dans la scène 3D : aucune position d'écran n'est supposée.
/// </remarks>
public sealed class BadgeDetector
{
    private readonly PinTemplate _template;
    private readonly float[] _centeredTemplate;
    private readonly double _templateNorm;

    /// <summary>
    /// Prépare le détecteur à partir de l'icône vectorielle de l'épingle du jeu.
    /// </summary>
    /// <param name="pinSvg">Contenu du fichier <c>mobiapp_icon_current_location.svg</c>.</param>
    public BadgeDetector(string pinSvg)
    {
        _template = PinTemplate.FromSvg(pinSvg, ScanConstants.DetectorTemplatePinHeight);
        var values = _template.Plane.Pixels;
        var mean = values.Average();
        _centeredTemplate = values.Select(v => v - mean).ToArray();
        _templateNorm = Math.Sqrt(_centeredTemplate.Sum(v => (double)v * v));
    }

    /// <summary>
    /// Cherche le badge dans une capture d'écran.
    /// </summary>
    /// <param name="capture">Capture BGRA8888 ou RGBA8888, à sa résolution d'origine.</param>
    /// <returns>Au plus <see cref="ScanConstants.DetectorCandidates"/> candidats, du meilleur score au moins bon.</returns>
    public IReadOnlyList<BadgeCandidate> Detect(SKBitmap capture)
    {
        return Detect(ScanPlane.FromLuminance(capture));
    }

    /// <summary>
    /// Cherche le badge dans la luminance d'une capture d'écran.
    /// </summary>
    /// <param name="luminance">Luminance (0–255) de la capture, à sa résolution d'origine.</param>
    /// <returns>Au plus <see cref="ScanConstants.DetectorCandidates"/> candidats, du meilleur score au moins bon.</returns>
    public IReadOnlyList<BadgeCandidate> Detect(ScanPlane luminance)
    {
        // Réduction à la hauteur de travail : les échelles et la vérification du texte s'y font.
        var k = Math.Min(1.0, (double)ScanConstants.DetectorWorkHeight / luminance.Height);
        var work = k < 1.0
            ? luminance.Resize((int)(luminance.Width * k), (int)(luminance.Height * k), ScanResampleFilter.Box)
            : luminance;

        var tw = _template.Plane.Width;
        var th = _template.Plane.Height;
        var candidates = new List<BadgeCandidate>();
        foreach (var fraction in ScanConstants.DetectorPinHeightFractions)
        {
            // L'image est mise à l'échelle pour que l'épingle cherchée ait la taille du gabarit.
            var pinHeight = fraction * luminance.Height * k;
            var r = ScanConstants.DetectorTemplatePinHeight / pinHeight;
            var scaled = work.Resize(Math.Max(8, (int)(work.Width * r)), Math.Max(8, (int)(work.Height * r)), ScanResampleFilter.Triangle);
            if (scaled.Width < tw || scaled.Height < th)
            {
                continue;
            }

            var map = ComputeNccMap(scaled, out var mapWidth);
            foreach (var (x, y, score) in FindPeaks(map, mapWidth, tw, th))
            {
                var centerX = (x + tw / 2.0) / r / k;
                var centerY = (y + th / 2.0) / r / k;
                var bonus = ComputeTextBonus(work, centerX * k, centerY * k, pinHeight);
                candidates.Add(new BadgeCandidate(centerX, centerY, pinHeight / k, score + bonus, score, bonus));
            }
        }

        // Fusion des doublons trouvés à plusieurs échelles : on garde le meilleur score.
        var result = new List<BadgeCandidate>();
        foreach (var candidate in candidates.OrderByDescending(c => c.Score))
        {
            if (result.All(o => Math.Abs(candidate.CenterX - o.CenterX) > o.PinHeight || Math.Abs(candidate.CenterY - o.CenterY) > o.PinHeight))
            {
                result.Add(candidate);
                if (result.Count >= ScanConstants.DetectorCandidates)
                {
                    break;
                }
            }
        }

        return result;
    }

    // Énergie de gradient horizontal dans la bande où doivent se trouver les chiffres, comparée à deux bandes témoins
    // au-dessus et au-dessous du badge. Coordonnées et hauteur d'épingle en pixels de travail.
    private static double ComputeTextBonus(ScanPlane work, double centerX, double centerY, double pinHeight)
    {
        var x0 = (int)(centerX + ScanConstants.DetectorTextBandStart * pinHeight);
        var x1 = (int)(centerX + ScanConstants.DetectorTextBandEnd * pinHeight);
        double Band(double y0, double y1) => work.MeanHorizontalGradient(x0, (int)Math.Max(0, y0), x1, (int)Math.Min(work.Height, y1));

        var text = Band(centerY - ScanConstants.DetectorTextBandHalfHeight * pinHeight, centerY + ScanConstants.DetectorTextBandHalfHeight * pinHeight);
        var inner = ScanConstants.DetectorControlBandInner * pinHeight;
        var outer = ScanConstants.DetectorControlBandOuter * pinHeight;
        var control = (Band(centerY - outer, centerY - inner) + Band(centerY + inner, centerY + outer)) / 2;
        return ScanConstants.DetectorTextBonusWeight * Math.Log((text + 1) / (control + 1));
    }

    // Corrélation normalisée du gabarit en chaque position (coin haut gauche) de l'image ; 0 là où l'image est unie.
    private float[] ComputeNccMap(ScanPlane image, out int mapWidth)
    {
        var tw = _template.Plane.Width;
        var th = _template.Plane.Height;
        var width = image.Width;
        var mw = width - tw + 1;
        var mh = image.Height - th + 1;
        mapWidth = mw;
        var map = new float[mw * mh];
        var pixels = image.Pixels;
        var template = _centeredTemplate;
        var templateNorm = _templateNorm;
        var n = (double)(tw * th);
        var minVariance = n * ScanConstants.DetectorMinStdDev * ScanConstants.DetectorMinStdDev;

        Parallel.For(0, mh, () => (Acc: new float[mw], Sum: new double[width], SumSq: new double[width]), (y, _, buffers) =>
        {
            var (acc, colSum, colSumSq) = buffers;
            Array.Clear(acc);
            Array.Clear(colSum);
            Array.Clear(colSumSq);

            // Numérateur : somme des produits image × gabarit centré, ligne de gabarit par ligne de gabarit.
            for (var i = 0; i < th; i++)
            {
                var rowStart = (y + i) * width;
                for (var j = 0; j < tw; j++)
                {
                    var coefficient = template[i * tw + j];
                    if (coefficient != 0f)
                    {
                        MultiplyAdd(coefficient, pixels.AsSpan(rowStart + j, mw), acc);
                    }
                }

                for (var x = 0; x < width; x++)
                {
                    double v = pixels[rowStart + x];
                    colSum[x] += v;
                    colSumSq[x] += v * v;
                }
            }

            // Variance locale sous le gabarit par fenêtre glissante sur les sommes de colonnes.
            double s1 = 0, s2 = 0;
            for (var x = 0; x < tw; x++)
            {
                s1 += colSum[x];
                s2 += colSumSq[x];
            }

            var outRow = y * mw;
            for (var x = 0; x < mw; x++)
            {
                if (x > 0)
                {
                    s1 += colSum[x + tw - 1] - colSum[x - 1];
                    s2 += colSumSq[x + tw - 1] - colSumSq[x - 1];
                }

                var variance = s2 - s1 * s1 / n;
                map[outRow + x] = variance > minVariance ? (float)(acc[x] / (templateNorm * Math.Sqrt(variance))) : 0f;
            }

            return buffers;
        }, _ => { });
        return map;
    }

    // Meilleures positions de la carte puis suppression gloutonne des non-maxima (une position est écartée si elle est
    // à moins d'une taille de gabarit d'une position déjà retenue).
    private static List<(int X, int Y, double Score)> FindPeaks(float[] map, int mapWidth, int tw, int th)
    {
        var pool = new PriorityQueue<int, float>(ScanConstants.DetectorPeakPool + 1);
        for (var i = 0; i < map.Length; i++)
        {
            var value = map[i];
            if (pool.Count < ScanConstants.DetectorPeakPool)
            {
                pool.Enqueue(i, value);
            }
            else if (pool.TryPeek(out _, out var lowest) && value > lowest)
            {
                pool.EnqueueDequeue(i, value);
            }
        }

        var ordered = new (int Index, float Value)[pool.Count];
        var count = 0;
        while (pool.TryDequeue(out var index, out var value))
        {
            ordered[count++] = (index, value);
        }

        var peaks = new List<(int X, int Y, double Score)>();
        for (var i = ordered.Length - 1; i >= 0 && peaks.Count < ScanConstants.DetectorCandidates; i--)
        {
            var y = ordered[i].Index / mapWidth;
            var x = ordered[i].Index % mapWidth;
            if (peaks.All(p => Math.Abs(p.Y - y) >= th || Math.Abs(p.X - x) >= tw))
            {
                peaks.Add((x, y, ordered[i].Value));
            }
        }

        return peaks;
    }

    // destination[i] += coefficient × source[i], vectorisé.
    private static void MultiplyAdd(float coefficient, ReadOnlySpan<float> source, Span<float> destination)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated && destination.Length >= Vector<float>.Count)
        {
            var factor = new Vector<float>(coefficient);
            var last = destination.Length - Vector<float>.Count;
            for (; i <= last; i += Vector<float>.Count)
            {
                var result = new Vector<float>(destination[i..]) + factor * new Vector<float>(source[i..]);
                result.CopyTo(destination[i..]);
            }
        }

        for (; i < destination.Length; i++)
        {
            destination[i] += coefficient * source[i];
        }
    }
}
