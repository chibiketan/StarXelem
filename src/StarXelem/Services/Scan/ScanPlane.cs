using System.Runtime.InteropServices;

using SkiaSharp;

namespace StarXelem.Services.Scan;

/// <summary>
/// Image à un seul canal en nombres flottants (0–255), stockée ligne par ligne. Support du détecteur de badge :
/// luminance de la capture, réductions et gabarit de l'épingle.
/// </summary>
public sealed class ScanPlane
{
    /// <summary>
    /// Crée un plan vide (rempli de zéros).
    /// </summary>
    /// <param name="width">Largeur en pixels.</param>
    /// <param name="height">Hauteur en pixels.</param>
    public ScanPlane(int width, int height)
        : this(width, height, new float[width * height])
    {
    }

    /// <summary>
    /// Crée un plan sur un tableau existant (non copié).
    /// </summary>
    /// <param name="width">Largeur en pixels.</param>
    /// <param name="height">Hauteur en pixels.</param>
    /// <param name="pixels">Valeurs ligne par ligne, de taille <paramref name="width"/> × <paramref name="height"/>.</param>
    public ScanPlane(int width, int height, float[] pixels)
    {
        if (pixels.Length != width * height)
        {
            throw new ArgumentException("Taille du tableau incohérente avec les dimensions.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Largeur en pixels.</summary>
    public int Width { get; }

    /// <summary>Hauteur en pixels.</summary>
    public int Height { get; }

    /// <summary>Valeurs ligne par ligne.</summary>
    public float[] Pixels { get; }

    /// <summary>
    /// Luminance L = (R + G + B) / 3 d'un bitmap BGRA8888 ou RGBA8888. La couleur du badge n'est pas fiable (ciel
    /// clair, aberration chromatique) ; la luminance l'est dans tous les cas mesurés.
    /// </summary>
    /// <param name="bitmap">Capture d'écran (BGRA8888 ou RGBA8888 : l'ordre des canaux est indifférent ici).</param>
    /// <returns>Le plan de luminance, de même taille que la capture.</returns>
    public static ScanPlane FromLuminance(SKBitmap bitmap)
    {
        if (bitmap.ColorType != SKColorType.Bgra8888 && bitmap.ColorType != SKColorType.Rgba8888)
        {
            throw new ArgumentException($"Format de pixels non pris en charge : {bitmap.ColorType}.", nameof(bitmap));
        }

        var width = bitmap.Width;
        var height = bitmap.Height;
        var rowBytes = bitmap.RowBytes;
        var plane = new ScanPlane(width, height);
        var pixels = plane.Pixels;
        var source = bitmap.GetPixels();
        Parallel.For(0, height, () => new byte[width * 4], (y, _, row) =>
        {
            Marshal.Copy(source + y * (nint)rowBytes, row, 0, row.Length);
            var offset = y * width;
            for (var x = 0; x < width; x++)
            {
                var p = x * 4;
                pixels[offset + x] = (row[p] + row[p + 1] + row[p + 2]) / 3f;
            }

            return row;
        }, _ => { });
        GC.KeepAlive(bitmap);
        return plane;
    }

    /// <summary>
    /// Redimensionnement séparable avec antirepliement, même algorithme que la bibliothèque Pillow (Python) utilisée
    /// par le prototype et la chaîne d'entraînement : le noyau s'élargit quand on réduit.
    /// </summary>
    /// <param name="newWidth">Largeur cible.</param>
    /// <param name="newHeight">Hauteur cible.</param>
    /// <param name="filter">Noyau : boîte (moyenne de surface) ou triangle (bilinéaire).</param>
    /// <returns>Un nouveau plan.</returns>
    public ScanPlane Resize(int newWidth, int newHeight, ScanResampleFilter filter)
    {
        var horizontal = BuildCoefficients(Width, newWidth, filter);
        var vertical = BuildCoefficients(Height, newHeight, filter);

        // Passe horizontale : Height lignes × newWidth colonnes.
        var temp = new float[Height * newWidth];
        var src = Pixels;
        Parallel.For(0, Height, y =>
        {
            var rowOffset = y * Width;
            var outOffset = y * newWidth;
            for (var x = 0; x < newWidth; x++)
            {
                var (start, weights) = horizontal[x];
                var sum = 0f;
                for (var k = 0; k < weights.Length; k++)
                {
                    sum += src[rowOffset + start + k] * weights[k];
                }

                temp[outOffset + x] = sum;
            }
        });

        // Passe verticale.
        var result = new ScanPlane(newWidth, newHeight);
        var dst = result.Pixels;
        Parallel.For(0, newHeight, y =>
        {
            var (start, weights) = vertical[y];
            var outOffset = y * newWidth;
            var row = dst.AsSpan(outOffset, newWidth);
            for (var k = 0; k < weights.Length; k++)
            {
                var w = weights[k];
                var line = temp.AsSpan((start + k) * newWidth, newWidth);
                for (var x = 0; x < newWidth; x++)
                {
                    row[x] += line[x] * w;
                }
            }
        });
        return result;
    }

    /// <summary>
    /// Copie d'un rectangle de l'image ; hors de l'image, le pixel de bord le plus proche est répété (même règle que
    /// la chaîne d'entraînement).
    /// </summary>
    /// <param name="x0">Bord gauche (inclus).</param>
    /// <param name="y0">Bord haut (inclus).</param>
    /// <param name="x1">Bord droit (exclu), au moins <paramref name="x0"/> + 1.</param>
    /// <param name="y1">Bord bas (exclu), au moins <paramref name="y0"/> + 1.</param>
    /// <returns>Un nouveau plan.</returns>
    public ScanPlane Crop(int x0, int y0, int x1, int y1)
    {
        var width = Math.Max(1, x1 - x0);
        var height = Math.Max(1, y1 - y0);
        var result = new ScanPlane(width, height);
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Clamp(y0 + y, 0, Height - 1);
            for (var x = 0; x < width; x++)
            {
                result.Pixels[y * width + x] = Pixels[sy * Width + Math.Clamp(x0 + x, 0, Width - 1)];
            }
        }

        return result;
    }

    /// <summary>
    /// Image en niveaux de gris 8 bits (valeurs arrondies et bornées à 0–255), pour enregistrer un plan sur disque.
    /// </summary>
    /// <returns>Un nouveau bitmap <see cref="SKColorType.Gray8"/>, à libérer par l'appelant.</returns>
    public SKBitmap ToGray8Bitmap()
    {
        var bitmap = new SKBitmap(Width, Height, SKColorType.Gray8, SKAlphaType.Opaque);
        var bytes = new byte[Width * Height];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)Math.Clamp(MathF.Floor(Pixels[i] + 0.5f), 0f, 255f);
        }

        Marshal.Copy(bytes, 0, bitmap.GetPixels(), bytes.Length);
        return bitmap;
    }

    /// <summary>
    /// Moyenne de |L(x+1) − L(x)| (énergie de gradient horizontal) sur un rectangle, bornée à l'image. Les chiffres
    /// en donnent beaucoup, un fond uni ou un dégradé de ciel très peu.
    /// </summary>
    /// <param name="x0">Bord gauche (inclus).</param>
    /// <param name="y0">Bord haut (inclus).</param>
    /// <param name="x1">Bord droit (exclu).</param>
    /// <param name="y1">Bord bas (exclu).</param>
    /// <returns>La moyenne, ou 0 si le rectangle est vide une fois borné.</returns>
    public double MeanHorizontalGradient(int x0, int y0, int x1, int y1)
    {
        // Le gradient a une colonne de moins que l'image (différence entre voisins).
        x0 = Math.Max(0, x0);
        x1 = Math.Min(Width - 1, x1);
        y0 = Math.Max(0, y0);
        y1 = Math.Min(Height, y1);
        if (x1 <= x0 || y1 <= y0)
        {
            return 0;
        }

        var sum = 0.0;
        for (var y = y0; y < y1; y++)
        {
            var row = Pixels.AsSpan(y * Width, Width);
            for (var x = x0; x < x1; x++)
            {
                sum += Math.Abs(row[x + 1] - row[x]);
            }
        }

        return sum / ((double)(x1 - x0) * (y1 - y0));
    }

    // Coefficients d'un axe : pour chaque pixel de sortie, premier pixel source et poids normalisés.
    // Reprise de precompute_coeffs (Pillow, Resample.c).
    private static (int Start, float[] Weights)[] BuildCoefficients(int inSize, int outSize, ScanResampleFilter filter)
    {
        var support = filter == ScanResampleFilter.Box ? 0.5 : 1.0;
        var scale = (double)inSize / outSize;
        var filterScale = Math.Max(1.0, scale);
        support *= filterScale;
        var coefficients = new (int, float[])[outSize];
        for (var xx = 0; xx < outSize; xx++)
        {
            var center = (xx + 0.5) * scale;
            var xmin = Math.Max((int)(center - support + 0.5), 0);
            var xmax = Math.Min((int)(center + support + 0.5), inSize) - xmin;
            var weights = new double[Math.Max(0, xmax)];
            var total = 0.0;
            for (var x = 0; x < weights.Length; x++)
            {
                var t = (x + xmin - center + 0.5) / filterScale;
                var w = filter == ScanResampleFilter.Box
                    ? (t >= -0.5 && t < 0.5 ? 1.0 : 0.0)
                    : Math.Max(0.0, 1.0 - Math.Abs(t));
                weights[x] = w;
                total += w;
            }

            var normalized = new float[weights.Length];
            for (var x = 0; x < weights.Length; x++)
            {
                normalized[x] = total > 0 ? (float)(weights[x] / total) : 0f;
            }

            coefficients[xx] = (xmin, normalized);
        }

        return coefficients;
    }
}
