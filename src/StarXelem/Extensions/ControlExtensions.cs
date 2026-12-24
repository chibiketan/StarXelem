using Avalonia.Controls;
using Avalonia.Media;

namespace StarXelem.Extensions;

/// <summary>Aides pour les contrôles qui se dessinent eux-mêmes.</summary>
public static class ControlExtensions
{
    /// <summary>Pinceau de la charte pour le thème du contrôle.</summary>
    /// <param name="key">Clé de la ressource, par exemple <c>Sx.TextBrush</c>.</param>
    /// <param name="fallback">Pinceau si la ressource manque, gris par défaut.</param>
    public static IBrush FindBrush(this Control control, string key, IBrush? fallback = null) =>
        control.TryFindResource(key, control.ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback ?? Brushes.Gray;
}
