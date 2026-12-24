namespace StarXelem.Services.Planet;

/// <summary>Cellule gagnée par une distribution, après les conditions de zone et le départage.</summary>
/// <param name="Face">Face du cube (0 à 5).</param>
/// <param name="Cx">Indice de la cellule en u.</param>
/// <param name="Cy">Indice de la cellule en v.</param>
/// <param name="Distribution">Rang global de la distribution gagnante.</param>
public readonly record struct PlanetWinningCell(byte Face, int Cx, int Cy, byte Distribution)
{
    /// <summary>Clé de la cellule, indépendante de la face (<see cref="PlanetCell.Key"/>).</summary>
    internal long Key => new PlanetCell(Cx, Cy, 0).Key;
}
