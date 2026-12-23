using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace StarXelem.Services.Position.Screen;

/// <summary>Ligne « Zone: nyx1 Pos: … » lue à l'écran.</summary>
/// <param name="X">Position dans le repère <c>nyx1</c>, en mètres.</param>
/// <param name="Text">Les trois coordonnées telles qu'affichées, ex. « -971.5501km 244.7324km 66.1163km ».</param>
/// <param name="Margin">Plus petit écart entre le chiffre retenu et le deuxième choix (0 : hésitation totale).</param>
public sealed record DisplayInfoReading(double X, double Y, double Z, string Text, double Margin);

/// <summary>
/// Lit la position que le jeu affiche en haut à droite avec <c>r_DisplayInfo 1</c>. La police est à chasse fixe, d'une taille constante en
/// pixels du rendu du jeu, et le texte est calé à droite : chaque case est comparée à un modèle moyen de chaque caractère, et la forme de la
/// ligne (texte fixe, puis trois coordonnées) est imposée. Voir Documents/2026-12-23-nyx1-lecture-position-ecran.md.
/// </summary>
public sealed class DisplayInfoReader
{
    /// <summary>Taille de l'image attendue : coin en haut à droite du jeu, en pixels de son rendu.</summary>
    public const int Width = 600;
    public const int Height = 240;

    private const string ResourceName = "StarXelem.Services.Position.Screen.display-info-glyphs.json";
    private const string Digits = "0123456789";

    /// <summary>Début de la ligne, sans l'espace qui le sépare des coordonnées.</summary>
    private const string Prefix = "Zone: nyx1 Pos:";
    private const string PlanetName = "nyx1";

    /// <summary>Première ligne lue : celles d'au-dessus ne sont jamais des zones.</summary>
    private const int FirstRow = 20;

    /// <summary>Le dernier caractère est toujours « m » : sous cette ressemblance, la ligne est passée.</summary>
    private const double MinLastLetter = 0.45;

    /// <summary>Ressemblance à partir de laquelle un caractère compte en faveur d'une forme de ligne.</summary>
    private const double Neutral = 0.35;

    private const double MinPrefix = 0.5;
    private const double MinPlanetName = 0.4;
    private const double MinCharacter = 0.3;
    private const double MinMargin = 0.02;

    /// <summary>Formes d'une coordonnée, « # » pour un chiffre : 4 décimales en km, 2 en m.</summary>
    private static readonly string[] Forms =
        (from sign in new[] { "", "-" }
         from digits in Enumerable.Range(1, 4)
         from tail in new[] { ".####km", ".##m" }
         select sign + new string('#', digits) + tail).ToArray();

    private readonly int _cellWidth;
    private readonly int _cellHeight;
    private readonly double _pitch;
    private readonly double _rightMargin;
    private readonly int _columns;
    private readonly float[][] _glyphs;
    private readonly Dictionary<char, int> _index = [];

    private sealed record GlyphFile(int Width, int Height, double Pitch, double RightMargin, Dictionary<string, string> Glyphs);

    private sealed record Candidate(double Score, string Text, double[,] Scores);

    public DisplayInfoReader()
    {
        using var stream = typeof(DisplayInfoReader).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Ressource {ResourceName} introuvable.");
        var file = JsonSerializer.Deserialize<GlyphFile>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidOperationException($"Ressource {ResourceName} vide.");
        (_cellWidth, _cellHeight, _pitch, _rightMargin) = (file.Width, file.Height, file.Pitch, file.RightMargin);
        // la dernière case à gauche doit rester dans l'image, avec 2 pixels pour le calage
        _columns = (int)((Width - _rightMargin - 2) / _pitch);
        _glyphs = new float[file.Glyphs.Count][];
        foreach (var (name, data) in file.Glyphs)
        {
            var glyph = Convert.FromBase64String(data).Select(b => (float)(sbyte)b).ToArray();
            Normalize(glyph);
            _glyphs[_index.Count] = glyph;
            _index[name[0]] = _index.Count;
        }
    }

    /// <summary>Lit une image en niveaux de gris de <see cref="Width"/> × <see cref="Height"/> pixels ; <c>null</c> si la ligne n'y est pas, ou mal lisible.</summary>
    public DisplayInfoReading? Read(ReadOnlySpan<float> gray)
    {
        if (gray.Length != Width * Height)
        {
            throw new ArgumentException($"Image de {Width} × {Height} pixels attendue.", nameof(gray));
        }
        Candidate? best = null;
        var cell = new float[_cellWidth * _cellHeight];
        for (var row = FirstRow; row <= Height - _cellHeight; row++)
        {
            for (var shift = -1.5; shift <= 1.5; shift += 0.5)
            {
                var right = Width - _rightMargin + shift;
                Cut(gray, row, right - _pitch, cell);
                if (Dot(_glyphs[_index['m']], cell) < MinLastLetter)
                {
                    continue;
                }
                if (Fit(Score(gray, row, right, cell)) is { } candidate && (best is null || candidate.Score > best.Score))
                {
                    best = candidate;
                }
            }
        }
        return best is null ? null : Check(best);
    }

    /// <summary>Ressemblance de chaque case avec chaque caractère ; la case 0 est la dernière de la ligne.</summary>
    private double[,] Score(ReadOnlySpan<float> gray, int row, double right, float[] cell)
    {
        var scores = new double[_glyphs.Length, _columns];
        for (var i = 0; i < _columns; i++)
        {
            Cut(gray, row, right - (i + 1) * _pitch, cell);
            for (var g = 0; g < _glyphs.Length; g++)
            {
                scores[g, i] = Dot(_glyphs[g], cell);
            }
        }
        return scores;
    }

    /// <summary>Forme de ligne la plus vraisemblable, en plaçant les coordonnées de droite à gauche, puis le texte fixe.</summary>
    private Candidate? Fit(double[,] scores)
    {
        var bestDigit = new double[_columns];
        var bestAny = new double[_columns];
        for (var i = 0; i < _columns; i++)
        {
            bestDigit[i] = Digits.Max(d => scores[_index[d], i]);
            for (var g = 0; g < _glyphs.Length; g++)
            {
                bestAny[i] = Math.Max(bestAny[i], scores[g, i]);
            }
        }

        // case libre suivante → meilleure suite de coordonnées qui y mène
        var states = new Dictionary<int, (double Score, string Form)> { [0] = (0, "") };
        for (var k = 0; k < 3; k++)
        {
            var next = new Dictionary<int, (double Score, string Form)>();
            foreach (var (start, state) in states)
            {
                foreach (var form in Forms)
                {
                    var end = start + form.Length;
                    if (end + 1 >= _columns)
                    {
                        continue;
                    }
                    var score = state.Score + (Neutral - bestAny[end]) / 2; // une espace ne ressemble à rien
                    for (var i = 0; i < form.Length; i++)
                    {
                        var c = form[^(i + 1)];
                        score += (c == '#' ? bestDigit[start + i] : scores[_index[c], start + i]) - Neutral;
                    }
                    if (!next.TryGetValue(end + 1, out var known) || score > known.Score)
                    {
                        next[end + 1] = (score, form + (state.Form.Length > 0 ? " " + state.Form : ""));
                    }
                }
            }
            states = next;
        }

        Candidate? best = null;
        foreach (var (start, state) in states)
        {
            if (start + Prefix.Length > _columns)
            {
                continue;
            }
            var score = state.Score;
            for (var i = 0; i < Prefix.Length; i++)
            {
                if (Prefix[^(i + 1)] is var c && c != ' ')
                {
                    score += scores[_index[c], start + i] - Neutral;
                }
            }
            if (best is null || score > best.Score)
            {
                best = new Candidate(score, Prefix + " " + state.Form, scores);
            }
        }
        return best;
    }

    /// <summary>Remplace les « # » par les chiffres lus et refuse une ligne douteuse.</summary>
    private DisplayInfoReading? Check(Candidate candidate)
    {
        var (form, scores) = (candidate.Text, candidate.Scores);
        var text = new StringBuilder(form.Length);
        double prefix = 0, name = 0, lowest = 1, margin = 1;
        var nameStart = Prefix.IndexOf(PlanetName, StringComparison.Ordinal);
        for (var k = 0; k < form.Length; k++)
        {
            var column = form.Length - 1 - k;
            var c = form[k];
            if (c == ' ')
            {
                text.Append(c);
                continue;
            }
            if (c == '#')
            {
                var ranked = Digits.Select(d => (Digit: d, Score: scores[_index[d], column])).OrderByDescending(d => d.Score).Take(2).ToArray();
                text.Append(ranked[0].Digit);
                margin = Math.Min(margin, ranked[0].Score - ranked[1].Score);
                lowest = Math.Min(lowest, ranked[0].Score);
                continue;
            }
            text.Append(c);
            var score = scores[_index[c], column];
            if (k >= Prefix.Length)
            {
                lowest = Math.Min(lowest, score);
                continue;
            }
            prefix += score;
            if (k >= nameStart && k < nameStart + PlanetName.Length)
            {
                name += score;
                // le numéro de la planète distingue « nyx1 » d'une autre planète
                if (char.IsDigit(c) && Digits.Any(d => scores[_index[d], column] > score))
                {
                    return null;
                }
            }
        }
        if (prefix / Prefix.Count(c => c != ' ') < MinPrefix || name / PlanetName.Length < MinPlanetName || lowest < MinCharacter || margin < MinMargin)
        {
            return null;
        }
        var coordinates = text.ToString(Prefix.Length + 1, text.Length - Prefix.Length - 1);
        var values = coordinates.Split(' ').Select(ToMeters).ToArray();
        return new DisplayInfoReading(values[0], values[1], values[2], coordinates, margin);
    }

    private static double ToMeters(string coordinate)
    {
        var isKilometers = coordinate.EndsWith("km", StringComparison.Ordinal);
        return double.Parse(coordinate[..^(isKilometers ? 2 : 1)], CultureInfo.InvariantCulture) * (isKilometers ? 1000 : 1);
    }

    /// <summary>Extrait une case, avec un décalage horizontal d'une fraction de pixel, puis la normalise.</summary>
    private void Cut(ReadOnlySpan<float> gray, int row, double left, float[] cell)
    {
        var x = (int)Math.Floor(left);
        var part = (float)(left - x);
        for (var r = 0; r < _cellHeight; r++)
        {
            var line = gray.Slice((row + r) * Width + x, _cellWidth + 1);
            for (var c = 0; c < _cellWidth; c++)
            {
                cell[r * _cellWidth + c] = line[c] * (1 - part) + line[c + 1] * part;
            }
        }
        Normalize(cell);
    }

    /// <summary>Moyenne nulle et norme 1 : la comparaison ne dépend ni de la luminosité ni du contraste.</summary>
    private static void Normalize(float[] values)
    {
        var mean = values.Average();
        var norm = 0f;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] -= mean;
            norm += values[i] * values[i];
        }
        norm = MathF.Sqrt(norm) + 1e-6f;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] /= norm;
        }
    }

    private static double Dot(float[] a, float[] b)
    {
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
        {
            sum += new Vector<float>(a, i) * new Vector<float>(b, i);
        }
        var total = Vector.Sum(sum);
        for (; i < a.Length; i++)
        {
            total += a[i] * b[i];
        }
        return total;
    }
}
