using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace StarXelem.Components;

/// <summary>
/// Échelle de difficulté à cinq paliers (Impossible, Facile, Moyen, Difficile, Très difficile), validée avec la maquette A v3 de l'écran Minage :
/// segments de largeurs 1, 2, 2, 2 et 1,4, palier actif plein, autres atténués, et repère vertical à la position du temps de remplissage.
/// </summary>
public class DifficultyScale : Control
{
    /// <summary>Palier actif, de 0 (Impossible) à 4 (Très difficile) ; -1 : aucun palier ni repère.</summary>
    public static readonly StyledProperty<int> ActiveIndexProperty =
        AvaloniaProperty.Register<DifficultyScale, int>(nameof(ActiveIndex), -1);

    /// <summary>Position du repère, entre 0 et 1 sur toute la largeur.</summary>
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<DifficultyScale, double>(nameof(Position));

    private static readonly double[] Weights = [1, 2, 2, 2, 1.4];
    private static readonly string[] SegmentBrushes = ["Sx.DangerBrush", "Sx.SuccessBrush", "Sx.InfoBrush", "Sx.WarningBrush", "Sx.DangerBrush"];
    private const double Gap = 3;
    private const double SegmentTop = 6;
    private const double SegmentHeight = 6;
    private const double MarkerHeight = 18;
    private const double DimOpacity = 0.35;

    static DifficultyScale()
    {
        AffectsRender<DifficultyScale>(ActiveIndexProperty, PositionProperty);
    }

    public int ActiveIndex
    {
        get => GetValue(ActiveIndexProperty);
        set => SetValue(ActiveIndexProperty, value);
    }

    public double Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width;
        return new Size(width, MarkerHeight);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        var unit = (width - Gap * (Weights.Length - 1)) / Weights.Sum();
        var x = 0.0;
        for (var i = 0; i < Weights.Length; i++)
        {
            var segmentWidth = unit * Weights[i];
            using (context.PushOpacity(i == ActiveIndex ? 1 : DimOpacity))
            {
                context.DrawRectangle(Brush(SegmentBrushes[i]), null, new RoundedRect(new Rect(x, SegmentTop, segmentWidth, SegmentHeight), 2));
            }
            x += segmentWidth + Gap;
        }

        if (ActiveIndex >= 0)
        {
            var markerX = Math.Clamp(Position, 0, 1) * width;
            context.FillRectangle(Brush("Sx.TextBrush"), new Rect(Math.Clamp(markerX - 1, 0, Math.Max(0, width - 2)), 0, 2, MarkerHeight));
        }
    }

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var resource) && resource is IBrush brush ? brush : Brushes.Gray;
}
