namespace StarXelem.Services.Planet;

/// <summary>
/// Dernières tuiles de la couche intermédiaire lues par un fil. Une cellule de 7,6 m tient dans une tuile de 61 m : ses points (jusqu'à 340)
/// et les variantes de la confiance relisent les quatre mêmes tuiles, dont chacune coûte trois calculs d'altitude.
/// </summary>
/// <remarks>À réserver à un seul fil. Les quatre tuiles voisines d'un point ont des parités différentes : elles ne se chassent jamais l'une l'autre.</remarks>
public sealed class MediumTileCache
{
    private readonly Entry[] _entries = new Entry[4];

    /// <summary>Texture et rotation de la tuile, calculées par <paramref name="terrain"/> à la première demande.</summary>
    public (int Layer, int Rotation) Get(PlanetTerrain terrain, int face, double ix, double iy, double tileSize)
    {
        ref var entry = ref _entries[((int)ix & 1) | (((int)iy & 1) << 1)];
        // une entrée neuve a une taille nulle : elle ne correspond à aucune tuile
        if (entry.TileSize != tileSize || entry.Ix != ix || entry.Iy != iy || entry.Face != face)
        {
            entry = new Entry(face, ix, iy, tileSize, terrain.Tile(face, ix, iy, tileSize));
        }
        return entry.Tile;
    }

    private readonly record struct Entry(int Face, double Ix, double Iy, double TileSize, (int Layer, int Rotation) Tile);
}
