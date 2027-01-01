namespace StarXelem.Services.Planet;

/// <summary>
/// Grille de 16 cm sur laquelle le jeu recale chaque point candidat avant d'y lire le terrain (<c>0x1429ed830</c>, <c>0x142afcf50</c>).
/// </summary>
/// <remarks>
/// <para>
/// La face est découpée en 128 × 128 régions de 15,6 km. La grille est posée dans le plan tangent au centre de la région, à l'altitude du sol en ce centre
/// (relief de la couche intermédiaire compris), puis le déplacement est ramené sur la face du cube.
/// </para>
/// <para>
/// Un point bouge de 11 cm au plus dans le plan tangent. C'est assez pour changer de cellule, ou pour faire apparaître ou disparaître un rocher.
/// </para>
/// <para>
/// Le centre et le résultat sont arrondis en simple précision, comme dans le jeu. L'arrondi du centre, de 2 à 6 cm, décale toute la grille de la région.
/// </para>
/// </remarks>
public sealed class PlanetSpawnLattice
{
    /// <summary>Pas de la grille, en mètres : 21 km en 2¹⁷ pas.</summary>
    public const double Step = 21000.0 / (1 << 17);

    /// <summary>
    /// Déplacement maximal d'un point sur la face, en mètres, arrondi au-dessus : une demi-diagonale de pas, étirée trois fois au plus vers les coins du cube
    /// (34 cm), plus les arrondis en simple précision de la position et de son numéro de cellule (<see cref="PlanetGrid.SpawnCell"/>, 9 cm).
    /// </summary>
    public const double MaxShift = .45;

    /// <summary>Régions par côté de face (<c>w_ReferencePositionLevel</c> = 7).</summary>
    private const int RegionsPerSide = 1 << RegionLevel;

    private const int RegionLevel = 7;

    /// <summary>Décalage d'un indice de tuile de niveau 14 vers sa région.</summary>
    private const int TileToRegionShift = 14 - RegionLevel;

    private readonly PlanetTerrain _terrain;
    private readonly double _radius;
    private readonly double _tileSize;
    private readonly double _regionSize;

    // altitude du centre de chaque région, calculée à la première demande (NaN : pas encore)
    private readonly float[] _altitudes = new float[6 * RegionsPerSide * RegionsPerSide];

    public PlanetSpawnLattice(PlanetTerrain terrain)
    {
        _terrain = terrain;
        _radius = terrain.Radius;
        _tileSize = terrain.Grid.TileSize;
        _regionSize = 2 * _radius / RegionsPerSide;
        Array.Fill(_altitudes, float.NaN);
    }

    /// <summary>Repère de la grille pour les points d'une tuile de niveau 14.</summary>
    public TileFrame Frame(int face, int tileX, int tileY) => new(this, face, tileX, tileY);

    private float RegionAltitude(int face, int regionX, int regionY, double u, double v)
    {
        // deux fils peuvent calculer la même région : ils trouvent la même valeur
        ref var altitude = ref _altitudes[(face * RegionsPerSide + regionY + RegionsPerSide / 2) * RegionsPerSide + regionX + RegionsPerSide / 2];
        if (float.IsNaN(altitude))
        {
            altitude = (float)_terrain.AltitudeWithRelief(face, u, v);
        }
        return altitude;
    }

    /// <summary>Plan tangent de la région d'une tuile, et passage de ce plan à la face autour de la tuile.</summary>
    public readonly struct TileFrame
    {
        private readonly int _face;
        private readonly double _planetRadius;
        private readonly double _centerRadius;
        private readonly UnitVector _axisX;
        private readonly UnitVector _axisY;
        private readonly double _originU;
        private readonly double _originV;

        // déplacement sur la face pour un mètre le long de chaque axe du plan
        private readonly double _uPerX;
        private readonly double _vPerX;
        private readonly double _uPerY;
        private readonly double _vPerY;

        internal TileFrame(PlanetSpawnLattice lattice, int face, int tileX, int tileY)
        {
            _face = face;
            _planetRadius = lattice._radius;

            int regionX = tileX >> TileToRegionShift, regionY = tileY >> TileToRegionShift;
            var regionU = (regionX + .5) * lattice._regionSize;
            var regionV = (regionY + .5) * lattice._regionSize;
            var direction = UnitVector.FromCube(face, regionU, regionV, _planetRadius);
            double altitude = lattice.RegionAltitude(face, regionX, regionY, regionU, regionV);
            double cx = (float)(direction.X * _planetRadius + direction.X * altitude);
            double cy = (float)(direction.Y * _planetRadius + direction.Y * altitude);
            double cz = (float)(direction.Z * _planetRadius + direction.Z * altitude);
            _centerRadius = (float)((float)(PlanetMath.Length(cx, cy, cz) - _planetRadius) + (float)_planetRadius);

            // base orthonormée de Duff autour de la direction du centre
            var n = UnitVector.FromPosition(cx, cy, cz);
            var s = n.Z >= 0 ? 1.0 : -1.0;
            var a = -1 / (s + n.Z);
            var b = n.X * n.Y * a;
            _axisX = new UnitVector(1 + s * n.X * n.X * a, s * b, -s * n.X);
            _axisY = new UnitVector(b, s + n.Y * n.Y * a, -n.Y);

            // dérivées au centre de la tuile, par différences de ±1 m
            var centerU = (tileX + .5) * lattice._tileSize;
            var centerV = (tileY + .5) * lattice._tileSize;
            _originU = (float)centerU;
            _originV = (float)centerV;
            var (x0, y0) = Project(centerU - 1, centerV);
            var (x1, y1) = Project(centerU + 1, centerV);
            var (x2, y2) = Project(centerU, centerV - 1);
            var (x3, y3) = Project(centerU, centerV + 1);
            double xu = (x1 - x0) / 2, yu = (y1 - y0) / 2, xv = (x3 - x2) / 2, yv = (y3 - y2) / 2;
            var determinant = xu * yv - xv * yu;
            _uPerX = yv / determinant;
            _vPerX = -yu / determinant;
            _uPerY = -xv / determinant;
            _vPerY = xu / determinant;
        }

        /// <summary>Position sur la face du point recalé.</summary>
        public (double U, double V) Snap(double u, double v)
        {
            var (x, y) = Project(u, v);
            var dx = Math.Floor(x / Step + .5) * Step - x;
            var dy = Math.Floor(y / Step + .5) * Step - y;
            return (Round(u + dx * _uPerX + dy * _uPerY, _originU), Round(v + dx * _vPerX + dy * _vPerY, _originV));
        }

        private (double X, double Y) Project(double u, double v)
        {
            var p = UnitVector.FromCube(_face, u, v, _planetRadius);
            return (_centerRadius * p.Dot(_axisX), _centerRadius * p.Dot(_axisY));
        }

        // le jeu ajoute, en simple précision, le décalage dans la tuile au centre de la tuile
        private static double Round(double value, double origin) => (float)((float)(value - origin) + (float)origin);
    }
}
