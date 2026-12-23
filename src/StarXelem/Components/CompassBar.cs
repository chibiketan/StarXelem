using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace StarXelem.Components;

/// <summary>
/// Bande de compas comme celle du HUD : 120° centrés sur le cap du vaisseau (trait blanc) ; le losange or marque la cible, et reste au bord de
/// la bande quand elle est hors du champ.
/// </summary>
public class CompassBar : Control
{
    private const double Span = 120;

    public static readonly StyledProperty<double?> HeadingProperty = AvaloniaProperty.Register<CompassBar, double?>(nameof(Heading));

    public static readonly StyledProperty<double?> TargetProperty = AvaloniaProperty.Register<CompassBar, double?>(nameof(Target));

    static CompassBar()
    {
        AffectsRender<CompassBar>(HeadingProperty, TargetProperty);
        ClipToBoundsProperty.OverrideDefaultValue<CompassBar>(true);
    }

    /// <summary>Cap du vaisseau, en degrés.</summary>
    public double? Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    /// <summary>Cap de la cible, en degrés.</summary>
    public double? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Heading is not { } heading)
        {
            return;
        }
        double w = Bounds.Width, h = Bounds.Height;
        var line = Brush("Sx.LineBrush");
        var secondary = Brush("Sx.SecondaryBrush");
        context.FillRectangle(line, new Rect(0, 0, w, 1));
        context.FillRectangle(line, new Rect(0, h - 1, w, 1));

        double X(double degrees) => w / 2 + Delta(heading, degrees) * w / Span;
        var typeface = new Typeface(this.TryFindResource("Sx.FontMono", ActualThemeVariant, out var f) && f is FontFamily mono ? mono : FontFamily.Default);
        for (var d = (int)Math.Ceiling((heading - Span / 2) / 5) * 5; d <= heading + Span / 2; d += 5)
        {
            var x = X(d);
            var tick = d % 15 == 0 ? 9 : 5;
            context.FillRectangle(secondary, new Rect(x - 0.5, h - tick, 1, tick));
            if (d % 30 != 0 || x <= 12 || x >= w - 12)
            {
                continue;
            }
            var text = new FormattedText(Label(d), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, secondary);
            context.DrawText(text, new Point(x - text.Width / 2, 2));
        }

        // sous les libellés, sinon le trait cache celui du cap suivi
        context.FillRectangle(Brush("Sx.TextBrush"), new Rect(w / 2 - 1, 16, 2, h - 16));
        if (Target is { } target)
        {
            const double r = 7;
            var x = Math.Clamp(X(target), r, w - r);
            var diamond = new StreamGeometry();
            using (var g = diamond.Open())
            {
                g.BeginFigure(new Point(x, 20 - r), true);
                g.LineTo(new Point(x + r, 20));
                g.LineTo(new Point(x, 20 + r));
                g.LineTo(new Point(x - r, 20));
                g.EndFigure(true);
            }
            context.DrawGeometry(Brush("Sx.AccentBrush"), null, diamond);
        }
    }

    private static double Delta(double from, double to) => ((to - from) % 360 + 540) % 360 - 180;

    private static string Label(int degrees) => ((degrees % 360 + 360) % 360) switch
    {
        0 => "N",
        90 => "E",
        180 => "S",
        270 => "O",
        var d => d.ToString(CultureInfo.InvariantCulture),
    };

    private IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;
}
