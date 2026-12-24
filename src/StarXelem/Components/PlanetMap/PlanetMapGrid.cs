using SkiaSharp;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Components.PlanetMap;

/// <summary>Quadrillage de la vue de près.</summary>
internal sealed class PlanetMapGrid
{
    /// <summary>Largeur de vue sous laquelle le quadrillage et les rochers un par un s'affichent.</summary>
    public const double MaxWidth = 1000;

    /// <summary>Côté minimal d'un carreau, en pixels.</summary>
    private const double MinGridPixels = 80;

    /// <summary>Point fixe du quadrillage, pour qu'il suive le terrain quand la carte se déplace.</summary>
    private UnitVector? _anchor;

    /// <summary>La vue est assez proche pour le quadrillage et les rochers un par un.</summary>
    public static bool IsVisible(PlanetMapView view) => view.ViewWidthMeters <= MaxWidth;

    /// <summary>Côté d'un carreau du quadrillage, en mètres : 1, 2 ou 5 × une puissance de dix.</summary>
    public static double Step(double metersPerPixel)
    {
        var min = MinGridPixels * metersPerPixel;
        var power = Math.Pow(10, Math.Floor(Math.Log10(min)));
        foreach (var k in new[] { 1, 2, 5 })
        {
            if (k * power >= min)
            {
                return k * power;
            }
        }
        return 10 * power;
    }

    /// <summary>Quadrillage nord-sud et est-ouest par-dessus le relief, sous 1 km de large : une ligne sur cinq est plus marquée.</summary>
    public void Draw(SKCanvas canvas, PlanetMapView view, SKColor color)
    {
        if (!IsVisible(view))
        {
            return;
        }
        double ax = 0, ay = 0;
        if (_anchor is not { } anchor || !view.Project(anchor, out ax, out ay) || Math.Abs(ax) + Math.Abs(ay) > 20_000 / view.MetersPerPixel)
        {
            _anchor = PlanetMapView.ToVector(view.CenterLatitude, view.CenterLongitude);
            ax = view.Width / 2;
            ay = view.Height / 2;
        }
        var step = Step(view.MetersPerPixel) / view.MetersPerPixel;
        using var minor = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = color.WithAlpha(28) };
        using var major = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = color.WithAlpha(70) };
        for (var i = (long)Math.Ceiling(-ax / step); ax + i * step <= view.Width; i++)
        {
            var x = (float)(ax + i * step);
            canvas.DrawLine(x, 0, x, (float)view.Height, i % 5 == 0 ? major : minor);
        }
        for (var i = (long)Math.Ceiling(-ay / step); ay + i * step <= view.Height; i++)
        {
            var y = (float)(ay + i * step);
            canvas.DrawLine(0, y, (float)view.Width, y, i % 5 == 0 ? major : minor);
        }
    }
}
