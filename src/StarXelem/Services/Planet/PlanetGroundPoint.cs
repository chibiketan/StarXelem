namespace StarXelem.Services.Planet;

/// <summary>Sol à un point d'apparition, tel que le jeu le mesure : altitude et inclinaison (<see cref="PlanetTerrain.GroundPoint"/>).</summary>
/// <param name="Altitude">Altitude en mètres, relief de la couche intermédiaire compris.</param>
/// <param name="RiseX">Montée du sol, en mètres par mètre, le long du premier axe stéréographique du point.</param>
/// <param name="RiseY">Montée le long du second axe.</param>
public readonly record struct PlanetGroundPoint(double Altitude, double RiseX, double RiseY)
{
    /// <summary>Pente : 1 − cos(angle).</summary>
    public double Slope => 1 - 1 / Math.Sqrt(1 + RiseX * RiseX + RiseY * RiseY);
}
