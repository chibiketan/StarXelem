namespace StarXelem.Models;

/// <summary>Vaisseaux possédés publiés par l'écran Mon hangar, avec la date de leur récupération.</summary>
/// <param name="Ships">Vaisseaux du compte.</param>
/// <param name="FetchedAt">Date de récupération auprès du jeu.</param>
/// <param name="IsFromCache">Vrai si les vaisseaux ont été relus du cache plutôt que chargés depuis le jeu.</param>
public sealed record OwnedFleet(IReadOnlyList<SpaceshipModel> Ships, DateTimeOffset FetchedAt, bool IsFromCache);
