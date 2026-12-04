using Avalonia;
using SkiaSharp;
using StarXelem.Data;

namespace StarXelem.Models;

/// <summary>Image capturée + origine du rectangle capturé en coordonnées écran (pixels physiques).</summary>
public sealed class CapturedFrame : IDisposable
{
    public SKBitmap Bitmap { get; }
    public int ScreenX { get; }
    public int ScreenY { get; }

    public CapturedFrame(SKBitmap bitmap, int screenX, int screenY)
    {
        Bitmap = bitmap;
        ScreenX = screenX;
        ScreenY = screenY;
    }

    public void Dispose() => Bitmap.Dispose();
}

/// <summary>Nombre lu sur le badge de signature et sa boîte en coordonnées écran.</summary>
/// <param name="RawText">Texte lu tel quel (avec séparateur de milliers).</param>
/// <param name="ScreenBounds">Zone lue, en pixels physiques de l'écran : l'overlay s'affiche sous elle.</param>
/// <param name="Confidence">Confiance du lecteur, de 0 à 1 : journal et bancs seulement, aucun seuil n'est appliqué.</param>
public sealed record SignatureCandidate(int Value, string RawText, PixelRect ScreenBounds, double Confidence);

/// <summary>Un candidat de signature détecté à l'écran et les lignes de la base qui lui correspondent.</summary>
public sealed record SignatureMatch(SignatureCandidate Candidate, IReadOnlyList<MineralSignatureEntity> Rows);
