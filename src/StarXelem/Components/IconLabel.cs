using Avalonia;
using Avalonia.Controls;
using PathShape = Avalonia.Controls.Shapes.Path;
using Avalonia.Layout;
using Avalonia.Media;

namespace StarXelem.Components;

/// <summary>
/// Icône suivie d'un texte, pour l'intérieur d'un bouton. L'icône porte les classes <c>pm-icon-box</c> et <c>pm-icon</c>, stylées par la vue.
/// </summary>
public sealed class IconLabel : StackPanel
{
    /// <summary>Tracé de l'icône, dans un carré de 24.</summary>
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<IconLabel, Geometry?>(nameof(Icon));

    /// <summary>Texte affiché après l'icône.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<IconLabel, string?>(nameof(Text));

    public IconLabel()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        var path = new PathShape { Classes = { "pm-icon" }, [!PathShape.DataProperty] = this[!IconProperty] };
        Children.Add(new Viewbox { Classes = { "pm-icon-box" }, Child = path });
        Children.Add(new TextBlock { VerticalAlignment = VerticalAlignment.Center, [!TextBlock.TextProperty] = this[!TextProperty] });
    }

    /// <inheritdoc cref="IconProperty"/>
    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <inheritdoc cref="TextProperty"/>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Stylé comme un <see cref="StackPanel"/>.</summary>
    protected override Type StyleKeyOverride => typeof(StackPanel);
}
