namespace StarXelem.Models;

/// <summary>Option <c>--map-view</c> : centre de la vue en degrés et largeur en kilomètres.</summary>
public sealed record MapViewOption(double Latitude, double Longitude, double WidthKm);
