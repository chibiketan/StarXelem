namespace StarXelem.Services.Planet.Points;

/// <summary>Serveur d'un point comparé à celui du joueur.</summary>
public enum PlanetServerMatch
{
    /// <summary>Le point n'a pas de serveur.</summary>
    Free,

    /// <summary>Le joueur n'est pas en jeu : rien à comparer.</summary>
    NotInGame,

    Same,

    /// <summary>Même nom (« Europe · 130 »), mais le numéro interne a changé : le serveur a été remplacé.</summary>
    Renumbered,

    Other,
}

/// <summary>Serveur de jeu, tiré de son identifiant : <c>pub_euw1b_13459838_130</c> est le 130 d'Europe, de numéro interne 13459838.</summary>
/// <param name="Id">Identifiant complet.</param>
/// <param name="Name">Nom court : « Europe · 130 », ou l'identifiant s'il n'a pas la forme attendue.</param>
/// <param name="Build">Numéro interne, vide si l'identifiant n'a pas la forme attendue.</param>
public sealed record PlanetServer(string Id, string Name, string Build)
{
    public static PlanetServer Parse(string id)
    {
        var parts = id.Split('_');
        return parts.Length == 4 && parts.All(p => p.Length > 0) ? new PlanetServer(id, $"{RegionOf(parts[1])} · {parts[3]}", parts[2]) : new PlanetServer(id, id, "");
    }

    /// <summary>Région d'un code d'hébergement (<c>euw1b</c>) ; le code lui-même s'il est inconnu.</summary>
    private static string RegionOf(string code) =>
        code.StartsWith("eu", StringComparison.OrdinalIgnoreCase) ? "Europe"
        : code.StartsWith("us", StringComparison.OrdinalIgnoreCase) ? "USA"
        : code.StartsWith("apse2", StringComparison.OrdinalIgnoreCase) ? "Australie"
        : code.StartsWith("ap", StringComparison.OrdinalIgnoreCase) ? "Asie"
        : code;

    /// <summary>Compare le serveur d'un point à celui du joueur.</summary>
    public static PlanetServerMatch Compare(string? pointServer, string? currentServer)
    {
        if (string.IsNullOrEmpty(pointServer))
        {
            return PlanetServerMatch.Free;
        }
        if (string.IsNullOrEmpty(currentServer))
        {
            return PlanetServerMatch.NotInGame;
        }
        return pointServer == currentServer ? PlanetServerMatch.Same
            : Parse(pointServer).Name == Parse(currentServer).Name ? PlanetServerMatch.Renumbered
            : PlanetServerMatch.Other;
    }

    /// <summary>Ligne d'avertissement de l'overlay, vide si le joueur est sur le bon serveur ou si rien n'est à comparer.</summary>
    public static string OverlayWarning(string? pointServer, string? currentServer) => Compare(pointServer, currentServer) switch
    {
        PlanetServerMatch.Other => $"Autre serveur : point sur {Parse(pointServer!).Name}, vous sur {Parse(currentServer!).Name}",
        PlanetServerMatch.Renumbered => $"Numéro différent : {Parse(pointServer!).Name} a changé depuis",
        _ => "",
    };
}
