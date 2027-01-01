using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using StarXelem.Services.Planet.Points;

namespace StarXelem.Components;

/// <summary>Icône d'un point de l'utilisateur dans un carré à angles coupés.</summary>
public sealed class PlanetPointTile : Control
{
    private static readonly Dictionary<string, Geometry> Icons = [];

    /// <summary>Clé de l'icône.</summary>
    public static readonly StyledProperty<string?> IconProperty = AvaloniaProperty.Register<PlanetPointTile, string?>(nameof(Icon));

    /// <summary>Couleur du tracé.</summary>
    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<PlanetPointTile, IBrush?>(nameof(Stroke));

    /// <summary>Fond du carré.</summary>
    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<PlanetPointTile>();

    /// <summary>Longueur de la coupe des angles, en pixels.</summary>
    public static readonly StyledProperty<double> CutSizeProperty = AvaloniaProperty.Register<PlanetPointTile, double>(nameof(CutSize), 7);

    /// <summary>Côté de l'icône, en pixels.</summary>
    public static readonly StyledProperty<double> IconSizeProperty = AvaloniaProperty.Register<PlanetPointTile, double>(nameof(IconSize), 15);

    static PlanetPointTile()
    {
        AffectsRender<PlanetPointTile>(IconProperty, StrokeProperty, BackgroundProperty, CutSizeProperty, IconSizeProperty);
    }

    /// <inheritdoc cref="IconProperty"/>
    public string? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <inheritdoc cref="StrokeProperty"/>
    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <inheritdoc cref="BackgroundProperty"/>
    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <inheritdoc cref="CutSizeProperty"/>
    public double CutSize
    {
        get => GetValue(CutSizeProperty);
        set => SetValue(CutSizeProperty, value);
    }

    /// <inheritdoc cref="IconSizeProperty"/>
    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public override void Render(DrawingContext context) =>
        Draw(context, Icon ?? "", new Rect(Bounds.Size), CutSize, IconSize, Background, null, Stroke ?? Brushes.Gray);

    /// <summary>Dessine le carré et son icône.</summary>
    /// <param name="border">Contour du carré, ou null.</param>
    public static void Draw(DrawingContext context, string icon, Rect rect, double cut, double iconSize, IBrush? background, IPen? border, IBrush stroke)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(rect.TopLeft, true);
            g.LineTo(new Point(rect.Right - cut, rect.Top));
            g.LineTo(new Point(rect.Right, rect.Top + cut));
            g.LineTo(rect.BottomRight);
            g.LineTo(new Point(rect.Left + cut, rect.Bottom));
            g.LineTo(new Point(rect.Left, rect.Bottom - cut));
            g.EndFigure(true);
        }
        context.DrawGeometry(background, border, shape);
        var scale = iconSize / 24;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(rect.Center.X - iconSize / 2, rect.Center.Y - iconSize / 2)))
        {
            context.DrawGeometry(null, new Pen(stroke, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), IconOf(icon));
        }
    }

    private static Geometry IconOf(string key)
    {
        var icon = PlanetUserPointLook.IconOf(key);
        if (!Icons.TryGetValue(icon.Key, out var geometry))
        {
            Icons[icon.Key] = geometry = StreamGeometry.Parse(icon.Path);
        }
        return geometry;
    }
}
