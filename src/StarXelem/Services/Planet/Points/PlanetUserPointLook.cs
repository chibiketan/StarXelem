namespace StarXelem.Services.Planet.Points;

/// <summary>Icône proposée pour un point.</summary>
/// <param name="Key">Nom enregistré et partagé : ne jamais le changer.</param>
/// <param name="Path">Tracé en contour, dans un carré de 24.</param>
public sealed record PlanetUserPointIcon(string Key, string Label, string Path);

/// <summary>Couleur proposée pour un point.</summary>
/// <param name="Key">Nom enregistré et partagé : ne jamais le changer.</param>
/// <param name="Argb">Couleur <c>0xAARRGGBB</c>.</param>
public sealed record PlanetUserPointColor(string Key, string Label, uint Argb);

/// <summary>Icônes et couleurs des points (maquette Documents/2026-12-27-maquettes-points-personnalises-nyx1.html, validée le 2027-01-01).</summary>
/// <remarks>Le bleu n'est pas proposé : c'est la couleur des hubs et du joueur.</remarks>
public static class PlanetUserPointLook
{
    public static IReadOnlyList<PlanetUserPointIcon> Icons { get; } =
    [
        new("ship", "Vaisseau", "M12 2l3 7 6 3-6 2-3 8-3-8-6-2 6-3z"),
        new("box", "Cache", "M3 7l9-4 9 4-9 4-9-4zM3 7v10l9 4 9-4V7M12 11v10"),
        new("danger", "Danger", "M12 3l10 18H2zM12 10v5M12 18v.01"),
        new("pick", "Minage", "M4 20l9-9M14 4c3 1 5 3 6 6l-3 1-4-4z"),
        new("home", "Base", "M3 11l9-7 9 7M5 10v10h14V10"),
        new("flag", "Rendez-vous", "M5 21V4h11l-2 4 2 4H5"),
        new("star", "Favori", "M12 3l2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9z"),
        new("pin", "Repère", "M12 21s-7-6.5-7-12a7 7 0 0 1 14 0c0 5.5-7 12-7 12zM12 6.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 1 0 0-5z"),
    ];

    public static IReadOnlyList<PlanetUserPointColor> Colors { get; } =
    [
        new("white", "Blanc", 0xFFF2F4F8), new("green", "Vert", 0xFF4FD1A5), new("orange", "Orange", 0xFFF08A4B),
        new("red", "Rouge", 0xFFF2666A), new("violet", "Violet", 0xFFC9A2FF), new("pink", "Rose", 0xFFFF8FB1),
    ];

    /// <summary>Icône d'un nouveau point, et d'un point dont la clé est inconnue.</summary>
    public static PlanetUserPointIcon DefaultIcon => Icons[^1];

    /// <summary>Couleur d'un nouveau point, et d'un point dont la clé est inconnue.</summary>
    public static PlanetUserPointColor DefaultColor => Colors[0];

    public static PlanetUserPointIcon IconOf(string key) => Icons.FirstOrDefault(i => i.Key == key) ?? DefaultIcon;

    public static PlanetUserPointColor ColorOf(string key) => Colors.FirstOrDefault(c => c.Key == key) ?? DefaultColor;
}
