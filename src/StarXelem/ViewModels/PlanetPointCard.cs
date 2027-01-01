using Avalonia.Media;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;

namespace StarXelem.ViewModels;

/// <summary>Partie de la fiche propre à un point de l'utilisateur.</summary>
public sealed record PlanetPointCard(
    string Icon, IBrush Brush, string Altitude, string Created, string Note, PlanetServerMatch Match, string ServerName, string ServerId, string ServerBadge, string ServerMessage)
{
    public bool HasNote => Note.Length > 0;

    public bool HasServer => ServerName.Length > 0;

    public bool HasServerMessage => ServerMessage.Length > 0;

    public bool IsSameServer => Match == PlanetServerMatch.Same;

    public bool IsServerWarning => Match is PlanetServerMatch.Other or PlanetServerMatch.Renumbered;

    /// <param name="currentServer">Serveur du joueur, ou null hors du jeu.</param>
    /// <param name="radius">Rayon de la planète, en mètres.</param>
    public static PlanetPointCard Create(PlanetUserPoint point, string? currentServer, double radius)
    {
        var item = new PlanetPointItem(point);
        var match = PlanetServer.Compare(point.Server, currentServer);
        var badge = match switch
        {
            PlanetServerMatch.Same => "Vous êtes sur ce serveur",
            PlanetServerMatch.Other => "Autre serveur",
            PlanetServerMatch.Renumbered => "Numéro différent",
            PlanetServerMatch.NotInGame => "Pas en jeu",
            _ => "",
        };
        var message = match switch
        {
            PlanetServerMatch.Other => $"Vous êtes sur {PlanetServer.Parse(currentServer!).Name}. Le vaisseau ou l'objet laissé ici n'y est sans doute pas.",
            PlanetServerMatch.Renumbered => $"Vous êtes bien sur {item.ServerName}, mais son numéro interne a changé ({PlanetServer.Parse(point.Server!).Build} → "
                                            + $"{PlanetServer.Parse(currentServer!).Build}). Ce que vous avez laissé ici a pu disparaître.",
            _ => "",
        };
        return new PlanetPointCard(point.Icon, item.Brush, PlanetMapFormat.Integer(Math.Round(PlanetMath.Length(point.X, point.Y, point.Z) - radius)),
            $"Créé le {point.CreatedUtc.ToLocalTime():dd/MM/yyyy}", point.Note, match, item.ServerName, point.Server ?? "", badge, message);
    }
}
