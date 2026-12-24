namespace StarXelem.Services.Planet.Map;

/// <summary>Demande de centrage de la carte : latitude et longitude en degrés, largeur de vue en mètres. Chaque instance est une nouvelle demande.</summary>
public sealed record PlanetMapCenterRequest(double Latitude, double Longitude, double WidthMeters)
{
    private static long _next;

    /// <summary>Numéro de la demande : deux demandes sur le même point restent différentes (la carte recentre même après un déplacement).</summary>
    public long Id { get; } = Interlocked.Increment(ref _next);

    /// <summary>Retour à la planète entière.</summary>
    public bool IsWholePlanet => double.IsPositiveInfinity(WidthMeters);

    public static PlanetMapCenterRequest WholePlanet() => new(0, 0, double.PositiveInfinity);
}
