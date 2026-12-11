namespace StarXelem.Services.Scan;

/// <summary>
/// Noyau de redimensionnement de <see cref="ScanPlane.Resize"/>.
/// </summary>
public enum ScanResampleFilter
{
    /// <summary>Moyenne de surface (réduction fidèle, sans flou supplémentaire).</summary>
    Box,

    /// <summary>Triangle (bilinéaire), élargi en réduction pour éviter le repliement.</summary>
    Triangle,
}
