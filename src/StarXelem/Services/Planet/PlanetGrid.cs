namespace StarXelem.Services.Planet;

/// <summary>Découpage des faces du cube : cellules de 2R / 2¹⁸ (7,63 m sur Nyx I) et tuiles de niveau 14 qui en regroupent 16 × 16 (122 m).</summary>
public sealed class PlanetGrid
{
    /// <summary>Cellules par côté de face (2¹⁸).</summary>
    public const int CellsPerSide = 1 << 18;

    /// <summary>Les indices de cellule vont de −2¹⁷ à 2¹⁷ − 1.</summary>
    public const int HalfCells = 1 << 17;

    /// <summary>Décalage d'un indice de cellule vers la tuile de niveau 14 qui la contient.</summary>
    public const int TileShift = 4;

    /// <summary>Tuiles de niveau 14 par côté de face.</summary>
    public const int TilesPerSide = CellsPerSide >> TileShift;

    private readonly float _inverseCellSize;

    public PlanetGrid(double radius)
    {
        Radius = radius;
        CellSize = 2 * radius / CellsPerSide;
        _inverseCellSize = 1f / (float)CellSize;
        TileSize = 2 * radius / TilesPerSide;
        MediumTileSize = radius / TilesPerSide;
    }

    /// <summary>Rayon de la planète, en mètres.</summary>
    public double Radius { get; }

    /// <summary>Côté d'une cellule, en mètres.</summary>
    public double CellSize { get; }

    /// <summary>Côté d'une tuile de niveau 14, en mètres : placement des points et étiquettes de biome.</summary>
    public double TileSize { get; }

    /// <summary>Côté d'une tuile de la couche intermédiaire, en mètres : R / 2¹⁴, soit 61 m sur Nyx I.</summary>
    public double MediumTileSize { get; }

    /// <summary>Position sur la face, en mètres, du centre d'une cellule.</summary>
    public (double U, double V) CellCenter(int cx, int cy) => ((cx + .5) * CellSize, (cy + .5) * CellSize);

    /// <summary>Cellule qui contient un point.</summary>
    public (int Face, int Cx, int Cy) CellAt(UnitVector p)
    {
        var (face, u, v) = p.ToCube(Radius);
        return (face, (int)Math.Floor(u / CellSize), (int)Math.Floor(v / CellSize));
    }

    /// <summary>Indice de la cellule d'un rocher le long d'un axe de la face.</summary>
    /// <remarks>
    /// Le jeu multiplie par l'inverse du côté, en simple précision (<c>0x142a09ef0</c>) : près d'un bord, un point peut compter dans la cellule voisine
    /// (à quelques centimètres près, loin du centre de la face).
    /// </remarks>
    public int SpawnCell(double position) => (int)MathF.Floor(_inverseCellSize * (float)position);

    /// <summary>Position sur la face, en mètres, du coin (petits u et v) de la tuile qui contient une cellule.</summary>
    public (double U, double V) TileCorner(int cx, int cy) => ((cx >> TileShift) * TileSize, (cy >> TileShift) * TileSize);
}
