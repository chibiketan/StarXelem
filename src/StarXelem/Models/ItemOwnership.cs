using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Sc.External.Common.Game.V1;
using Sc.External.Services.Entitygraph.V1;

namespace StarXelem.Models;

/// <summary>
/// Statut de propriété à signaler sur un objet : loué ou bricked (<c>EntityNodeProperties.OwnershipStatus</c>). Un objet bricked et un objet en
/// cours de bricking ont le même statut ; le jeu les départage avec <c>globalBrickTimer</c>, dont la valeur n'est pas relevée : seule la date de
/// début est affichée. Voir Documents/2026-11-26-analyse-objets-bricked.md.
/// </summary>
public sealed record ItemOwnership(OwnershipStatus Status, DateTime? Since)
{
    public bool IsRented => Status == OwnershipStatus.Rented;
    public bool IsBricked => Status == OwnershipStatus.Bricked;

    public string Label => IsBricked ? "Bricked" : "Loué";

    /// <summary>Infobulle : explication et date de début du statut quand elle est connue.</summary>
    public string Tooltip
    {
        get
        {
            var text = IsBricked
                ? "Objet bricked : il n'appartient plus légalement au joueur (ou est en cours de bricking)."
                : "Objet loué : il sera repris à la fin de la location.";
            return Since is { } since
                ? $"{text}\n{(IsBricked ? "Bricked depuis le" : "Horodatage de la location :")} {since.ToString("g", CultureInfo.CurrentCulture)}"
                : text;
        }
    }

    /// <summary>Statut à signaler pour une entité, ou <c>null</c> si elle n'est ni louée ni bricked.</summary>
    public static ItemOwnership? From(EntityNodeProperties? properties) => properties?.OwnershipStatus switch
    {
        OwnershipStatus.Rented or OwnershipStatus.Bricked => new ItemOwnership(properties.OwnershipStatus, ToDate(properties.OwnershipTimestamp)),
        _ => null
    };

    /// <summary>Date locale d'un horodatage protobuf, ou <c>null</c> s'il est absent ou nul (epoch).</summary>
    public static DateTime? ToDate(Timestamp? timestamp) =>
        timestamp == null || (timestamp.Seconds == 0 && timestamp.Nanos == 0) ? null : timestamp.ToDateTime().ToLocalTime();
}
