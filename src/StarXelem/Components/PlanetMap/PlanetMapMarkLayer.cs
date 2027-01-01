using System.Globalization;
using Avalonia;
using Avalonia.Media;
using SkiaSharp;
using StarXelem.Services.Planet.Map;
using PlanetMapRockSet = System.Collections.Generic.IReadOnlyDictionary<StarXelem.Services.Planet.Map.PlanetMapCellKey,
    System.Collections.Generic.IReadOnlyList<StarXelem.Services.Planet.Map.PlanetMapRock>>;

namespace StarXelem.Components.PlanetMap;

/// <summary>Amas et rochers de la carte : dessin, et recherche de celui qui est sous la souris.</summary>
internal sealed class PlanetMapMarkLayer
{
    /// <summary>Rayon du rond d'un amas, en pixels.</summary>
    public const double CircleRadius = 7;

    /// <summary>Les rochers d'un amas remplacent son rond quand le plus gros atteint ce diamètre à l'écran, en pixels.</summary>
    private const double MinRockPixels = 10;

    /// <summary>Au-delà de ce nombre d'amas dans la vue, ils sont dessinés en points de densité plutôt qu'en ronds.</summary>
    private const int MaxCircles = 2500;

    /// <summary>Au-delà de ce nombre de ronds, le nombre de rochers n'est pas écrit.</summary>
    private const int MaxCircleLabels = 600;

    /// <summary>Amas dessinés à la dernière image, avec leur position à l'écran (survol et clic).</summary>
    private readonly List<(double X, double Y, PlanetMapMark Mark)> _marks = [];

    /// <summary>Rochers dessinés un par un à la dernière image, avec leur rayon à l'écran.</summary>
    private readonly List<(double X, double Y, double Radius, PlanetMapMark Mark)> _rocks = [];

    /// <summary>Amas dont les rochers sont dessinés un par un : leur rond et leur nombre sont masqués.</summary>
    private readonly HashSet<PlanetMapMark> _detailed = new(ReferenceEqualityComparer.Instance);

    /// <summary>Les amas sont dessinés en ronds (et non en points de densité) à la dernière image.</summary>
    public bool AreCircles { get; private set; }

    /// <summary>Amas de la dernière image.</summary>
    public IEnumerable<PlanetMapCluster> Clusters => _marks.Select(m => m.Mark.Cluster);

    /// <summary>Amas : points de densité de loin ou quand ils sont trop nombreux, ronds de la couleur du minerai sinon.</summary>
    public void Draw(SKCanvas canvas, PlanetMapView view, IReadOnlyList<PlanetMapMark>? marks, PlanetMapRockSet? rocks, bool applyRule, SKColor outline)
    {
        _marks.Clear();
        _rocks.Clear();
        _detailed.Clear();
        if (marks is null || marks.Count == 0)
        {
            return;
        }
        var w = view.Width;
        var h = view.Height;
        // de près, un amas dont le centre est hors de la vue peut encore y avoir des rochers
        var margin = PlanetMapGrid.IsVisible(view) ? Math.Max(CircleRadius, 20 / view.MetersPerPixel) : CircleRadius;
        foreach (var mark in marks)
        {
            if (view.Project(mark.Point, out var x, out var y) && x >= -margin && y >= -margin && x <= w + margin && y <= h + margin)
            {
                _marks.Add((x, y, mark));
            }
        }
        AreCircles = view.IsAzimuthal && _marks.Count <= MaxCircles;
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        if (!AreCircles)
        {
            var r = view.IsAzimuthal ? 2.2f : 1.6f;
            foreach (var (x, y, mark) in _marks)
            {
                paint.Color = new SKColor(mark.Color).WithAlpha(210);
                canvas.DrawCircle((float)x, (float)y, r, paint);
            }
            return;
        }
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = outline };
        if (PlanetMapGrid.IsVisible(view) && rocks is not null)
        {
            DrawRocks(canvas, view, rocks, applyRule, paint, stroke);
        }
        foreach (var (x, y, mark) in _marks)
        {
            if (_detailed.Contains(mark))
            {
                continue;
            }
            paint.Color = new SKColor(mark.Color);
            canvas.DrawCircle((float)x, (float)y, (float)CircleRadius, paint);
            canvas.DrawCircle((float)x, (float)y, (float)CircleRadius, stroke);
        }
    }

    /// <summary>Rochers un par un, en disques à la taille de leur modèle, dès que le plus gros de l'amas est assez grand à l'écran.</summary>
    private void DrawRocks(SKCanvas canvas, PlanetMapView view, PlanetMapRockSet rocks, bool applyRule, SKPaint paint, SKPaint stroke)
    {
        foreach (var (_, _, mark) in _marks)
        {
            if (!rocks.TryGetValue(PlanetMapCellKey.Of(mark.Cluster), out var list))
            {
                continue;
            }
            var shown = list.Where(r => r.IsShown(applyRule)).ToList();
            if (shown.Count == 0 || shown.Max(r => r.Size) / view.MetersPerPixel < MinRockPixels)
            {
                continue;
            }
            _detailed.Add(mark);
            // les plus gros d'abord : un petit rocher posé contre un gros reste visible
            foreach (var rock in shown.OrderByDescending(r => r.Size))
            {
                if (!view.Project(rock.Point, out var x, out var y))
                {
                    continue;
                }
                var radius = rock.Size / 2 / view.MetersPerPixel;
                paint.Color = new SKColor(mark.Color).WithAlpha(215);
                canvas.DrawCircle((float)x, (float)y, (float)radius, paint);
                canvas.DrawCircle((float)x, (float)y, (float)radius, stroke);
                _rocks.Add((x, y, radius, mark));
            }
        }
    }

    /// <summary>Nombre de rochers prévus dans les ronds, quand il y en a plus d'un.</summary>
    public void DrawLabels(DrawingContext context, IBrush brush, Typeface typeface)
    {
        if (!AreCircles || _marks.Count > MaxCircleLabels)
        {
            return;
        }
        foreach (var (x, y, mark) in _marks)
        {
            if (mark.Rocks <= 1 || _detailed.Contains(mark))
            {
                continue;
            }
            var ft = new FormattedText(mark.Rocks.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, brush);
            context.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
        }
    }

    /// <summary>Amas ou rocher de la dernière image sous un point de l'écran.</summary>
    public PlanetMapMark? At(Point p)
    {
        PlanetMapMark? best = null;
        var bestD = double.MaxValue;
        foreach (var (x, y, radius, mark) in _rocks)
        {
            var d = Point.Distance(p, new Point(x, y));
            if (d < Math.Max(radius, 5) + 2 && d < bestD)
            {
                bestD = d;
                best = mark;
            }
        }
        if (best is not null)
        {
            return best;
        }
        bestD = AreCircles ? CircleRadius + 3 : 5.0;
        foreach (var (x, y, mark) in _marks)
        {
            if (_detailed.Contains(mark))
            {
                continue;
            }
            var d = Point.Distance(p, new Point(x, y));
            if (d < bestD)
            {
                bestD = d;
                best = mark;
            }
        }
        return best;
    }

    /// <summary>Position à l'écran d'un amas de la dernière image, ou null s'il n'y est pas.</summary>
    public Point? PositionOf(PlanetMapMark mark)
    {
        foreach (var (x, y, m) in _marks)
        {
            if (ReferenceEquals(m, mark))
            {
                return new Point(x, y);
            }
        }
        return null;
    }

    /// <summary>Cercle qui entoure les rochers d'un amas à la dernière image, ou null s'ils ne sont pas dessinés un par un.</summary>
    public (Point Center, double Radius)? RocksCircle(PlanetMapCluster cluster)
    {
        var key = PlanetMapCellKey.Of(cluster);
        var rocks = _rocks.Where(r => PlanetMapCellKey.Of(r.Mark.Cluster) == key).ToList();
        if (rocks.Count == 0)
        {
            return null;
        }
        var center = new Point((rocks.Min(r => r.X - r.Radius) + rocks.Max(r => r.X + r.Radius)) / 2, (rocks.Min(r => r.Y - r.Radius) + rocks.Max(r => r.Y + r.Radius)) / 2);
        return (center, rocks.Max(r => Point.Distance(center, new Point(r.X, r.Y)) + r.Radius));
    }

    /// <summary>Nombre d'amas de la dernière image dont le rond touche la vue.</summary>
    public int CountVisible(PlanetMapView view) =>
        _marks.Count(m => m.X >= -CircleRadius && m.Y >= -CircleRadius && m.X <= view.Width + CircleRadius && m.Y <= view.Height + CircleRadius);
}
