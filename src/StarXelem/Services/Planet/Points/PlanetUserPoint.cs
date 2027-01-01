namespace StarXelem.Services.Planet.Points;

/// <summary>Point placé par l'utilisateur sur la carte.</summary>
/// <param name="Icon">Clé de l'icône (<see cref="PlanetUserPointLook.Icons"/>).</param>
/// <param name="Color">Clé de la couleur (<see cref="PlanetUserPointLook.Colors"/>).</param>
/// <param name="Server">Identifiant du serveur associé (<c>pub_euw1b_13459838_130</c>), ou null.</param>
/// <param name="X">Position dans le repère tournant de la planète (<c>nyx1</c>), en mètres.</param>
public sealed record PlanetUserPoint(
    Guid Id, string Name, string Icon, string Color, string Note, string? Server, double X, double Y, double Z, DateTime CreatedUtc)
{
    /// <summary>Longueur maximale du nom.</summary>
    public const int MaxNameLength = 40;

    /// <summary>Longueur maximale de la note.</summary>
    public const int MaxNoteLength = 500;
}
