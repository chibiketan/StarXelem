using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.ML.OnnxRuntime;

namespace StarXelem.Services.Scan;

/// <summary>
/// Lit la valeur des badges de signature radar avec le modèle entraîné sur les polices du jeu, celle du badge changeant
/// avec le constructeur du vaisseau (<c>tools/scan-model</c>, exécuté par ONNX Runtime) : recadrage autour de l'épingle
/// trouvée par <see cref="BadgeDetector"/>, puis décodage
/// CTC (sans découpage en caractères). Tous les candidats sont lus en un seul passage ; la meilleure lecture est la
/// valeur bien formée de plus forte confiance.
/// </summary>
public sealed partial class BadgeReader : IDisposable
{
    /// <summary>Nom de la ressource embarquée du modèle ONNX.</summary>
    public const string ModelResourceName = "StarXelem.Resources.badge-reader.onnx";
    /// <summary>Nom de la ressource embarquée de la description du modèle.</summary>
    public const string MetadataResourceName = "StarXelem.Resources.badge-reader.json";

    private readonly InferenceSession _session;

    /// <summary>
    /// Charge un modèle.
    /// </summary>
    /// <param name="model">Contenu du fichier ONNX.</param>
    /// <param name="metadata">Description du modèle (<c>badge-reader.json</c>).</param>
    public BadgeReader(byte[] model, BadgeReaderMetadata metadata)
    {
        Metadata = metadata;
        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            InterOpNumThreads = 1,
        };
        _session = new InferenceSession(model, options);
    }

    /// <summary>Description du modèle chargé.</summary>
    public BadgeReaderMetadata Metadata { get; }

    /// <summary>
    /// Charge le modèle embarqué dans l'application.
    /// </summary>
    /// <returns>Le lecteur.</returns>
    public static BadgeReader LoadEmbedded()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var modelStream = assembly.GetManifestResourceStream(ModelResourceName)
            ?? throw new InvalidOperationException($"Ressource {ModelResourceName} absente.");
        using var metadataStream = assembly.GetManifestResourceStream(MetadataResourceName)
            ?? throw new InvalidOperationException($"Ressource {MetadataResourceName} absente.");
        using var memory = new MemoryStream();
        modelStream.CopyTo(memory);
        using var reader = new StreamReader(metadataStream, Encoding.UTF8);
        return new BadgeReader(memory.ToArray(), BadgeReaderMetadata.Parse(reader.ReadToEnd()));
    }

    /// <summary>
    /// Entrée du modèle pour un candidat : zone fixée en hauteurs d'épingle, redimensionnée à la taille d'entrée.
    /// </summary>
    /// <param name="luminance">Luminance (0–255) de la capture, dans le repère du candidat.</param>
    /// <param name="candidate">Candidat du détecteur.</param>
    /// <returns>Le recadrage (0–255), de la taille d'entrée du modèle.</returns>
    public ScanPlane CropInput(ScanPlane luminance, BadgeCandidate candidate)
    {
        var crop = Metadata.Crop;
        var p = candidate.PinHeight;
        var x0 = RoundHalfUp(candidate.CenterX + crop.Left * p);
        var y0 = RoundHalfUp(candidate.CenterY + crop.Top * p);
        var x1 = RoundHalfUp(candidate.CenterX + crop.Right * p);
        var y1 = RoundHalfUp(candidate.CenterY + crop.Bottom * p);
        return luminance.Crop(x0, y0, Math.Max(x1, x0 + 1), Math.Max(y1, y0 + 1))
            .Resize(Metadata.Input.Width, Metadata.Input.Height, ScanResampleFilter.Triangle);
    }

    /// <summary>
    /// Lit tous les candidats en un seul passage du modèle.
    /// </summary>
    /// <param name="luminance">Luminance (0–255) de la capture, dans le repère des candidats.</param>
    /// <param name="candidates">Candidats du détecteur.</param>
    /// <returns>Une lecture par candidat, dans le même ordre.</returns>
    public IReadOnlyList<BadgeReading> Read(ScanPlane luminance, IReadOnlyList<BadgeCandidate> candidates)
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var height = Metadata.Input.Height;
        var width = Metadata.Input.Width;
        var size = height * width;
        var input = new float[candidates.Count * size];
        for (var i = 0; i < candidates.Count; i++)
        {
            // Valeurs entières 0–255 comme les images d'entraînement (8 bits).
            var pixels = CropInput(luminance, candidates[i]).Pixels;
            for (var k = 0; k < size; k++)
            {
                input[i * size + k] = Math.Clamp(MathF.Floor(pixels[k] + 0.5f), 0f, 255f) / 255f;
            }
        }

        using var inputValue = OrtValue.CreateTensorValueFromMemory(input, [candidates.Count, 1, height, width]);
        var inputs = new Dictionary<string, OrtValue> { [Metadata.Input.Name] = inputValue };
        using var runOptions = new RunOptions();
        using var outputs = _session.Run(runOptions, inputs, [Metadata.Output.Name]);
        var output = outputs[0];
        var shape = output.GetTensorTypeAndShape().Shape;
        var steps = (int)shape[1];
        var classes = (int)shape[2];
        var logProbs = output.GetTensorDataAsSpan<float>();

        var readings = new List<BadgeReading>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            var (text, confidence) = Decode(logProbs.Slice(i * steps * classes, steps * classes), steps, classes);
            int? value = ValuePattern().IsMatch(text) ? int.Parse(text.Replace(",", string.Empty, StringComparison.Ordinal)) : null;
            readings.Add(new BadgeReading(candidates[i], text, value, confidence));
        }

        return readings;
    }

    /// <summary>
    /// Meilleure lecture : valeur bien formée de plus forte confiance parmi les candidats.
    /// </summary>
    /// <param name="luminance">Luminance (0–255) de la capture, dans le repère des candidats.</param>
    /// <param name="candidates">Candidats du détecteur.</param>
    /// <returns>La meilleure lecture, ou <c>null</c> si aucun candidat ne donne de valeur.</returns>
    public BadgeReading? ReadBest(ScanPlane luminance, IReadOnlyList<BadgeCandidate> candidates)
    {
        return SelectBest(Read(luminance, candidates));
    }

    /// <summary>
    /// Meilleure lecture parmi celles des candidats : valeur bien formée de plus forte confiance, sans seuil (au banc,
    /// la confiance ne sépare pas les lectures justes des fausses).
    /// </summary>
    /// <param name="readings">Lectures des candidats.</param>
    /// <returns>La meilleure lecture, ou <c>null</c> si aucune ne donne de valeur.</returns>
    public static BadgeReading? SelectBest(IEnumerable<BadgeReading> readings)
    {
        return readings.Where(r => r.Value is not null).MaxBy(r => r.Confidence);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _session.Dispose();
    }

    // Décodage CTC glouton : classe la plus probable à chaque pas, répétitions fusionnées, blancs retirés.
    // Confiance = probabilité minimale des caractères émis.
    private (string Text, double Confidence) Decode(ReadOnlySpan<float> logProbs, int steps, int classes)
    {
        var blank = Metadata.Output.Blank;
        var alphabet = Metadata.Output.Alphabet;
        var text = new StringBuilder();
        var confidence = 1.0;
        var previous = blank;
        for (var t = 0; t < steps; t++)
        {
            var row = logProbs.Slice(t * classes, classes);
            var best = 0;
            for (var k = 1; k < classes; k++)
            {
                if (row[k] > row[best])
                {
                    best = k;
                }
            }

            if (best != blank && best != previous)
            {
                text.Append(alphabet[best > blank ? best - 1 : best]);
                confidence = Math.Min(confidence, Math.Exp(row[best]));
            }

            previous = best;
        }

        return (text.ToString(), text.Length > 0 ? confidence : 0.0);
    }

    private static int RoundHalfUp(double value)
    {
        // Même arrondi que la chaîne d'entraînement (math.floor(v + 0.5)).
        return (int)Math.Floor(value + 0.5);
    }

    [GeneratedRegex(@"^[1-9]\d{0,2}(,\d{3})*$")]
    private static partial Regex ValuePattern();
}
