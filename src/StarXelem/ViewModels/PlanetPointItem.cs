using Avalonia.Media;
using Avalonia.Media.Immutable;
using StarXelem.Services.Planet.Points;

namespace StarXelem.ViewModels;

/// <summary>Point de l'utilisateur prêt à afficher : liste, recherche, fiche, aperçu d'un texte collé.</summary>
public sealed record PlanetPointItem(PlanetUserPoint Point)
{
    public string Name => Point.Name;

    /// <summary>Clé de l'icône.</summary>
    public string Icon => Point.Icon;

    public IBrush Brush { get; } = BrushOf(PlanetUserPointLook.ColorOf(Point.Color));

    /// <summary>Nom court du serveur, vide si le point n'en a pas.</summary>
    public string ServerName { get; } = Point.Server is { } server ? PlanetServer.Parse(server).Name : "";

    public static IBrush BrushOf(PlanetUserPointColor color) => new ImmutableSolidColorBrush(Avalonia.Media.Color.FromUInt32(color.Argb));
}
