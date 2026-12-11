using System.Text.Json;

namespace StarXelem.Services.Scan;

/// <summary>
/// Description du modèle de lecture du badge (<c>badge-reader.json</c>), écrite par la chaîne d'entraînement
/// <c>tools/scan-model</c> à côté du modèle ONNX : taille d'entrée, alphabet, zone de recadrage et empreintes des
/// ressources du jeu utilisées pour l'entraînement. L'application ne recopie aucune de ces valeurs.
/// </summary>
/// <param name="Format">Version du format du fichier.</param>
/// <param name="TrainedAt">Date de l'entraînement.</param>
/// <param name="Input">Entrée du modèle.</param>
/// <param name="Output">Sortie du modèle.</param>
/// <param name="Crop">Zone lue autour de l'épingle.</param>
/// <param name="GameAssets">Ressources du jeu ayant servi à l'entraînement.</param>
public sealed record BadgeReaderMetadata(
    int Format,
    string TrainedAt,
    BadgeReaderMetadata.InputSpec Input,
    BadgeReaderMetadata.OutputSpec Output,
    BadgeReaderMetadata.CropSpec Crop,
    BadgeReaderMetadata.GameAssetsSpec GameAssets)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Lit la description JSON du modèle.
    /// </summary>
    /// <param name="json">Contenu de <c>badge-reader.json</c>.</param>
    /// <returns>La description.</returns>
    public static BadgeReaderMetadata Parse(string json)
    {
        return JsonSerializer.Deserialize<BadgeReaderMetadata>(json, JsonOptions)
            ?? throw new FormatException("Description du lecteur de badge vide.");
    }

    /// <summary>Entrée du modèle : image de luminance (R + G + B) / 3 divisée par 255.</summary>
    /// <param name="Name">Nom de l'entrée ONNX.</param>
    /// <param name="Height">Hauteur en pixels.</param>
    /// <param name="Width">Largeur en pixels.</param>
    public sealed record InputSpec(string Name, int Height, int Width);

    /// <summary>Sortie du modèle : log-probabilités (lot, pas de temps, classes) à décoder en CTC.</summary>
    /// <param name="Name">Nom de la sortie ONNX.</param>
    /// <param name="Blank">Indice de la classe « blanc ».</param>
    /// <param name="Alphabet">Caractères des classes suivantes, dans l'ordre.</param>
    public sealed record OutputSpec(string Name, int Blank, string Alphabet);

    /// <summary>Zone lue, en hauteurs d'épingle depuis le centre de l'épingle (x vers la droite, y vers le bas).</summary>
    /// <param name="Left">Bord gauche.</param>
    /// <param name="Right">Bord droit.</param>
    /// <param name="Top">Bord haut.</param>
    /// <param name="Bottom">Bord bas.</param>
    public sealed record CropSpec(double Left, double Right, double Top, double Bottom);

    /// <summary>Ressources du jeu utilisées pour l'entraînement.</summary>
    /// <param name="Channel">Canal du jeu (LIVE, PTU…).</param>
    /// <param name="Font">Fichier de polices.</param>
    /// <param name="PinIcon">Icône de l'épingle.</param>
    /// <param name="BadgeFonts">Polices du badge apprises, selon le constructeur du vaisseau (absent avant le multipolice).</param>
    public sealed record GameAssetsSpec(string? Channel, AssetSpec Font, AssetSpec PinIcon, IReadOnlyList<BadgeFontSpec>? BadgeFonts);

    /// <summary>Un fichier du jeu et son empreinte SHA-256.</summary>
    /// <param name="File">Nom du fichier.</param>
    /// <param name="Sha256">Empreinte SHA-256 en hexadécimal minuscule.</param>
    public sealed record AssetSpec(string File, string Sha256);

    /// <summary>Police du badge (Heading1 de <c>TextFieldWidgetStandard</c>) pour un groupe de constructeurs.</summary>
    /// <param name="Export">Nom d'export de la police dans <c>fonts_en.swf</c> (ex. <c>$Billboard</c>).</param>
    /// <param name="ScaleModifier">Facteur d'échelle de la fiche de police.</param>
    /// <param name="Styles">Styles de HUD qui y mènent (ex. <c>s_misc_hud</c>).</param>
    /// <param name="Manufacturers">Codes des constructeurs (ex. <c>ARGO</c>).</param>
    public sealed record BadgeFontSpec(string Export, double? ScaleModifier, IReadOnlyList<string> Styles, IReadOnlyList<string> Manufacturers);
}
