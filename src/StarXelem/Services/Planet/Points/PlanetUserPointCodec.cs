using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using StarXelem.Services.Position;

namespace StarXelem.Services.Planet.Points;

/// <summary>
/// Texte à partager d'un point : <c>SXP1.</c> puis un tableau JSON en base64 « URL ». Ce n'est pas un chiffrement : le texte n'est pas lisible d'un coup
/// d'œil, mais n'importe qui peut le décoder.
/// </summary>
public static partial class PlanetUserPointCodec
{
    private const string Prefix = "SXP1.";

    /// <summary>Un point de longueur maximale tient dans 3 000 caractères : bien au-delà, ce n'est pas un point.</summary>
    private const int MaxLength = 8000;

    /// <summary>Distance minimale au centre de la planète : le rayon de Nyx I est de 1 000 km.</summary>
    private const double MinDistanceToCenter = 950_000;

    private const string NotAPoint = "Ce texte n'est pas un point StarXelem.";
    private const string Damaged = "Texte incomplet ou abîmé : recopiez-le en entier.";

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Texte à partager : nom, icône, couleur, position (à 10 cm près), note et serveur.</summary>
    public static string Encode(PlanetUserPoint point)
    {
        object?[] values = [point.Name, point.Icon, point.Color, Math.Round(point.X, 1), Math.Round(point.Y, 1), Math.Round(point.Z, 1), point.Note, point.Server];
        return Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(values, Options)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>Lit un texte partagé, même entouré d'autres mots ou coupé par des retours à la ligne. Le point obtenu est nouveau.</summary>
    /// <param name="error">Raison du refus, à afficher ; vide si le texte est vide.</param>
    public static bool TryDecode(string? text, [NotNullWhen(true)] out PlanetUserPoint? point, out string error)
    {
        point = null;
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        var start = text.IndexOf(Prefix, StringComparison.Ordinal);
        if (start < 0 || text.Length > MaxLength)
        {
            error = start < 0 && AnyVersion().IsMatch(text) ? "Ce point vient d'une version plus récente de StarXelem." : NotAPoint;
            return false;
        }
        var body = text[(start + Prefix.Length)..];
        // d'abord le premier mot (une phrase peut suivre), puis tout le reste recollé (le texte a pu être coupé en plusieurs lignes)
        var read = Read(Word().Match(body).Value) ?? Read(Spaces().Replace(body, ""));
        if (read is null)
        {
            error = Damaged;
            return false;
        }
        if (PlanetMath.Length(read.X, read.Y, read.Z) is not (>= MinDistanceToCenter and <= IPlayerPositionService.MaxDistanceToCenter))
        {
            error = "La position de ce point n'est pas sur Nyx I.";
            return false;
        }
        point = read;
        return true;
    }

    private static PlanetUserPoint? Read(string base64)
    {
        try
        {
            var padded = base64.Replace('-', '+').Replace('_', '/').PadRight((base64.Length + 3) / 4 * 4, '=');
            var json = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Convert.FromBase64String(padded));
            using var document = JsonDocument.Parse(json);
            var v = document.RootElement;
            if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() < 8)
            {
                return null;
            }
            var name = CleanName(v[0].GetString());
            return new PlanetUserPoint(Guid.NewGuid(), name.Length > 0 ? name : "Point partagé", PlanetUserPointLook.IconOf(v[1].GetString() ?? "").Key,
                PlanetUserPointLook.ColorOf(v[2].GetString() ?? "").Key, CleanNote(v[6].GetString()), CleanServer(v[7].GetString()),
                v[3].GetDouble(), v[4].GetDouble(), v[5].GetDouble(), DateTime.UtcNow);
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Nom sur une ligne, sans caractère de contrôle, à la longueur permise.</summary>
    public static string CleanName(string? name) =>
        Cut(new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(), PlanetUserPoint.MaxNameLength).TrimEnd();

    /// <summary>Note sans caractère de contrôle autre que le retour à la ligne, à la longueur permise.</summary>
    public static string CleanNote(string? note) =>
        Cut(new string((note ?? "").Where(c => c == '\n' || !char.IsControl(c)).ToArray()).Trim(), PlanetUserPoint.MaxNoteLength).TrimEnd();

    private static string? CleanServer(string? server) => server is not null && ServerId().IsMatch(server) ? server : null;

    /// <summary>Coupe un texte sans séparer les deux moitiés d'un caractère (emoji).</summary>
    private static string Cut(string text, int length) =>
        text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    [GeneratedRegex(@"\bSXP\d+\.")]
    private static partial Regex AnyVersion();

    [GeneratedRegex("^[A-Za-z0-9_-]*")]
    private static partial Regex Word();

    [GeneratedRegex(@"[\s`]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^[A-Za-z0-9_.\-]{1,64}\z")]
    private static partial Regex ServerId();
}
