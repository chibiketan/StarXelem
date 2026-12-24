using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace StarXelem.Components;

/// <summary>
/// Plage à deux poignées (maquette de la carte, filtres « Rochers » et « Pente ») : piste Ligne, plage choisie et poignées en Accent.
/// Les valeurs sont arrondies au pas <see cref="Step"/>.
/// </summary>
public sealed class RangeSlider : Control
{
    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<RangeSlider, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<RangeSlider, double>(nameof(Maximum), 10);

    public static readonly StyledProperty<double> LowerValueProperty =
        AvaloniaProperty.Register<RangeSlider, double>(nameof(LowerValue), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> UpperValueProperty =
        AvaloniaProperty.Register<RangeSlider, double>(nameof(UpperValue), 10, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> StepProperty =
        AvaloniaProperty.Register<RangeSlider, double>(nameof(Step), 1);

    private const double ThumbRadius = 7;
    private Thumb _dragged;

    static RangeSlider()
    {
        AffectsRender<RangeSlider>(MinimumProperty, MaximumProperty, LowerValueProperty, UpperValueProperty);
        FocusableProperty.OverrideDefaultValue<RangeSlider>(true);
        HeightProperty.OverrideDefaultValue<RangeSlider>(22);
    }

    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double LowerValue
    {
        get => GetValue(LowerValueProperty);
        set => SetValue(LowerValueProperty, value);
    }

    public double UpperValue
    {
        get => GetValue(UpperValueProperty);
        set => SetValue(UpperValueProperty, value);
    }

    public double Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    private double Left => ThumbRadius + 1;

    private double TrackWidth => Math.Max(1, Bounds.Width - 2 * (ThumbRadius + 1));

    private double ToX(double value) => Left + (Maximum > Minimum ? (value - Minimum) / (Maximum - Minimum) : 0) * TrackWidth;

    private double ToValue(double x)
    {
        var v = Minimum + Math.Clamp((x - Left) / TrackWidth, 0, 1) * (Maximum - Minimum);
        return Step > 0 ? Math.Round(v / Step) * Step : v;
    }

    public override void Render(DrawingContext context)
    {
        var y = Bounds.Height / 2;
        var line = Brush("Sx.LineBrush");
        var accent = Brush("Sx.AccentBrush");
        context.DrawLine(new Pen(line, 3, lineCap: PenLineCap.Round), new Point(Left, y), new Point(Left + TrackWidth, y));
        var x0 = ToX(LowerValue);
        var x1 = ToX(UpperValue);
        context.DrawLine(new Pen(accent, 3, lineCap: PenLineCap.Round), new Point(x0, y), new Point(x1, y));
        var ring = new Pen(Brush("Sx.SurfaceBrush"), 2);
        context.DrawEllipse(accent, ring, new Point(x0, y), ThumbRadius, ThumbRadius);
        context.DrawEllipse(accent, ring, new Point(x1, y), ThumbRadius, ThumbRadius);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var x = e.GetPosition(this).X;
        var d0 = Math.Abs(x - ToX(LowerValue));
        var d1 = Math.Abs(x - ToX(UpperValue));
        _dragged = LowerValue.Equals(UpperValue) ? Thumb.Either : d0 < d1 ? Thumb.Lower : Thumb.Upper;
        e.Pointer.Capture(this);
        Move(x);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragged != Thumb.None)
        {
            Move(e.GetPosition(this).X);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragged = Thumb.None;
        e.Pointer.Capture(null);
    }

    /// <summary>Capture perdue sans relâchement (Alt+Tab pendant un glissement) : la poignée ne doit plus suivre la souris.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragged = Thumb.None;
    }

    private void Move(double x)
    {
        var v = ToValue(x);
        if (_dragged == Thumb.Either)
        {
            if (v.Equals(LowerValue))
            {
                return;
            }
            _dragged = v < LowerValue ? Thumb.Lower : Thumb.Upper;
        }
        if (_dragged == Thumb.Lower)
        {
            v = Math.Min(v, UpperValue);
            if (!v.Equals(LowerValue))
            {
                SetCurrentValue(LowerValueProperty, v);
            }
        }
        else
        {
            v = Math.Max(v, LowerValue);
            if (!v.Equals(UpperValue))
            {
                SetCurrentValue(UpperValueProperty, v);
            }
        }
    }

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    /// <summary>Poignée tenue par la souris.</summary>
    private enum Thumb
    {
        None,
        Lower,
        Upper,

        /// <summary>Poignées confondues : le sens du premier mouvement dira laquelle bouge.</summary>
        Either,
    }
}
