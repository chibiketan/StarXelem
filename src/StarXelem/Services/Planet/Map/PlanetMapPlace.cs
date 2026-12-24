namespace StarXelem.Services.Planet.Map;

/// <summary>Lieu de la planète.</summary>
/// <param name="Kind">Réglage de carte (<c>Hub</c>, <c>General</c>…), ou vide sans fiche de navigation.</param>
/// <param name="X">Position dans le repère <c>nyx1</c>, en mètres.</param>
public sealed record PlanetMapPlace(string Name, string Kind, bool IsHub, double X, double Y, double Z);
