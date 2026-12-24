namespace StarXelem.Models;

/// <summary>Option <c>--map-player</c> : position simulée du joueur, en degrés, mètres au-dessus du rayon de la planète et secondes.</summary>
public sealed record MapPlayerOption(double Latitude, double Longitude, double Altitude, double AgeSeconds);
