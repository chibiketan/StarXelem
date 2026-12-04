using System.Xml.Linq;

using SkiaSharp;

namespace StarXelem.Services.Scan;

/// <summary>
/// Gabarit de l'épingle du badge de signature radar, dessiné à partir de l'icône vectorielle du jeu
/// (<c>mobiapp_icon_current_location.svg</c> du <c>Data.p4k</c>) : épingle et ellipse de base, remplissage pair-impair,
/// antirepliement par sur-échantillonnage 4×4 puis moyenne, 1 px de marge autour. Valeurs de 0 (fond) à 1 (épingle).
/// </summary>
public sealed class PinTemplate
{
    private const int Supersampling = 4;

    private PinTemplate(ScanPlane plane, double pinHeight)
    {
        Plane = plane;
        PinHeight = pinHeight;
    }

    /// <summary>Le gabarit dessiné (marge comprise).</summary>
    public ScanPlane Plane { get; }

    /// <summary>Hauteur de l'icône dans le gabarit, en pixels (sans la marge).</summary>
    public double PinHeight { get; }

    /// <summary>
    /// Dessine l'icône SVG à la hauteur demandée.
    /// </summary>
    /// <param name="svgText">Contenu du fichier SVG (seuls les attributs <c>d</c> des éléments <c>path</c> sont lus).</param>
    /// <param name="pinHeight">Hauteur de l'icône en pixels (sans la marge).</param>
    /// <returns>Le gabarit.</returns>
    public static PinTemplate FromSvg(string svgText, double pinHeight)
    {
        using var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        foreach (var d in XDocument.Parse(svgText).Descendants().Where(e => e.Name.LocalName == "path").Select(e => (string?)e.Attribute("d")))
        {
            if (string.IsNullOrWhiteSpace(d))
            {
                continue;
            }

            using var part = SKPath.ParseSvgPathData(d) ?? throw new FormatException($"Chemin SVG illisible : {d}");
            path.AddPath(part);
        }

        var bounds = path.TightBounds;
        if (bounds.Height <= 0 || bounds.Width <= 0)
        {
            throw new FormatException("L'icône SVG ne contient aucun tracé.");
        }

        var scale = pinHeight / bounds.Height;
        var width = (int)Math.Ceiling(bounds.Width * scale) + 2;
        var height = (int)Math.Ceiling(pinHeight) + 2;

        // Dessin à 4× sans dégradé de bord, puis moyenne 4×4 : même antirepliement que le prototype Python.
        using var bitmap = new SKBitmap(width * Supersampling, height * Supersampling, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = false, Style = SKPaintStyle.Fill })
        {
            canvas.Clear(SKColors.Black);
            canvas.Translate(Supersampling, Supersampling);
            canvas.Scale((float)(scale * Supersampling));
            canvas.Translate(-bounds.Left, -bounds.Top);
            canvas.DrawPath(path, paint);
        }

        var pixels = bitmap.GetPixelSpan();
        var rowBytes = bitmap.RowBytes;
        var plane = new ScanPlane(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                for (var sy = 0; sy < Supersampling; sy++)
                {
                    var row = (y * Supersampling + sy) * rowBytes;
                    for (var sx = 0; sx < Supersampling; sx++)
                    {
                        sum += pixels[row + (x * Supersampling + sx) * 4 + 1];
                    }
                }

                plane.Pixels[y * width + x] = sum / (255f * Supersampling * Supersampling);
            }
        }

        return new PinTemplate(plane, pinHeight);
    }
}
