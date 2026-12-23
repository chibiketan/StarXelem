using System.Globalization;
using System.Text.RegularExpressions;

namespace StarXelem.Services.Position;

/// <summary>
/// Lit le texte copié par la commande <c>/showlocation</c> du jeu : <c>Coordinates: x:%f y:%f z:%f</c>, en mètres, dans le repère
/// <c>Root</c> du système, point décimal du format C (fonction <c>0x1467d00e0</c>, LIVE 5.0.205.33738).
/// </summary>
public static partial class ShowLocationParser
{
    [GeneratedRegex(@"Coordinates:\s*x:(-?\d+(?:\.\d+)?)\s+y:(-?\d+(?:\.\d+)?)\s+z:(-?\d+(?:\.\d+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex CoordinatesRegex();

    /// <summary>Extrait la position du texte ; faux si le texte ne contient pas de coordonnées <c>/showlocation</c>.</summary>
    public static bool TryParse(string? text, out double x, out double y, out double z)
    {
        x = y = z = 0;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        var m = CoordinatesRegex().Match(text);
        if (!m.Success)
        {
            return false;
        }
        x = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        y = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        z = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return true;
    }
}
