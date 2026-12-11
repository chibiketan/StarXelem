using StarBreaker.Common;

namespace StarXelem.Services.Mining;

/// <summary>GUID du minage : la base et le DataCore ne les écrivent pas toujours sous la même forme.</summary>
public static class MiningIds
{
    /// <summary>Forme canonique d'un GUID (celle de <see cref="CigGuid"/>), ou la valeur nettoyée si elle n'en est pas un.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }
        try
        {
            return new CigGuid(value.Trim()).ToString();
        }
        catch (Exception)
        {
            return value.Trim().Trim('{', '}');
        }
    }

    public static bool Same(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
}
