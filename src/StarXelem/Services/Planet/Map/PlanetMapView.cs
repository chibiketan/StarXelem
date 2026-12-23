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

/// <summary>
/// Vue de la carte : centre, échelle et projection.
/// <list type="bullet">
/// <item>Vue lointaine (plus de <see cref="AzimuthalMaxWidth"/> de large) : latitude et longitude, l'axe des longitudes multiplié par le cosinus
/// de la latitude du centre, pour que les formes du centre ne changent pas au passage à la projection locale.</item>
/// <item>Vue locale : projection azimutale équidistante centrée sur la vue ; les distances et les caps depuis le centre y sont justes.</item>
/// </list>
/// Latitude = asin(z / r), longitude = atan2(y, x), dans le repère <c>nyx1</c> ; le nord est vers +z. Les coordonnées d'écran vont vers la droite et vers le bas.
/// </summary>
public sealed class PlanetMapView
{
    /// <summary>Largeur de vue sous laquelle la projection devient azimutale équidistante, en mètres.</summary>
    public const double AzimuthalMaxWidth = 600_000;

    /// <summary>Échelle la plus fine, en mètres par pixel.</summary>
    public const double MinMetersPerPixel = 0.05;

    private const double Deg = Math.PI / 180;

    public PlanetMapView(double radius)
    {
        Radius = radius;
        MetersPerPixel = 2 * Math.PI * radius / 1000;
    }

    /// <summary>Rayon de la planète, en mètres.</summary>
    public double Radius { get; }

    public double CenterLatitude { get; private set; }

    public double CenterLongitude { get; private set; }

    public double MetersPerPixel { get; private set; }

    public double Width { get; private set; } = 1000;

    public double Height { get; private set; } = 600;

    /// <summary>Largeur de la vue au centre, en mètres.</summary>
    public double ViewWidthMeters => Width * MetersPerPixel;

    public bool IsAzimuthal => ViewWidthMeters <= AzimuthalMaxWidth;

    /// <summary>Échelle la plus large : le tour de la planète à l'équateur tient dans la largeur.</summary>
    public double MaxMetersPerPixel => 2 * Math.PI * Radius / Math.Max(1, Width);

    /// <summary>Pixels par degré de latitude.</summary>
    private double PixelsPerDegree => Radius * Deg / MetersPerPixel;

    public void Resize(double width, double height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Clamp();
    }

    /// <summary>Planète entière, centrée sur l'équateur et le méridien 0.</summary>
    public void ShowWholePlanet()
    {
        CenterLatitude = 0;
        CenterLongitude = 0;
        MetersPerPixel = MaxMetersPerPixel;
        Clamp();
    }

    /// <summary>Centre la vue sur un point, avec la largeur indiquée (en mètres) si elle est donnée.</summary>
    public void CenterOn(double latitude, double longitude, double? widthMeters = null)
    {
        CenterLatitude = latitude;
        CenterLongitude = Wrap(longitude);
        if (widthMeters is { } w)
        {
            MetersPerPixel = w / Width;
        }
        Clamp();
    }

    /// <summary>Point de la sphère unité d'une latitude et d'une longitude, en degrés.</summary>
    public static UnitVector ToVector(double latitude, double longitude)
    {
        var (sa, ca) = Math.SinCos(latitude * Deg);
        var (so, co) = Math.SinCos(longitude * Deg);
        return new UnitVector(ca * co, ca * so, sa);
    }

    /// <summary>Latitude et longitude d'un point, en degrés.</summary>
    public static (double Latitude, double Longitude) ToLatLon(double x, double y, double z)
    {
        var r = Math.Sqrt(x * x + y * y + z * z);
        return (Math.Asin(Math.Clamp(z / r, -1, 1)) / Deg, Math.Atan2(y, x) / Deg);
    }

    /// <summary>Position à l'écran d'un point de la sphère unité.</summary>
    /// <returns>Faux si le point est trop loin du centre pour la projection locale (plus d'un quart de tour).</returns>
    public bool Project(UnitVector p, out double sx, out double sy)
    {
        if (IsAzimuthal)
        {
            var (n, e, u) = Basis();
            var cos = Dot(p, n);
            var px = Dot(p, e);
            var py = Dot(p, u);
            var len = Math.Sqrt(px * px + py * py);
            // atan2 plutôt qu'acos : précis aussi pour les petits angles (vues de quelques centaines de mètres)
            var c = Math.Atan2(len, cos);
            var k = len < 1e-15 ? 0 : Radius * c / len / MetersPerPixel;
            sx = Width / 2 + px * k;
            sy = Height / 2 - py * k;
            return c < Math.PI / 2;
        }
        var (lat, lon) = ToLatLon(p.X, p.Y, p.Z);
        ProjectLatLon(lat, lon, out sx, out sy);
        return true;
    }

    /// <summary>Position à l'écran d'une latitude et d'une longitude (vue lointaine : longitude ramenée à ±180° du centre).</summary>
    public bool ProjectLatLon(double latitude, double longitude, out double sx, out double sy)
    {
        if (IsAzimuthal)
        {
            return Project(ToVector(latitude, longitude), out sx, out sy);
        }
        var k = PixelsPerDegree;
        sx = Width / 2 + Wrap(longitude - CenterLongitude) * Math.Cos(CenterLatitude * Deg) * k;
        sy = Height / 2 - (latitude - CenterLatitude) * k;
        return true;
    }

    /// <summary>Point de la sphère unité sous un pixel de l'écran, ou null hors de la planète (vue lointaine, au-delà des pôles).</summary>
    public UnitVector? Unproject(double sx, double sy)
    {
        if (IsAzimuthal)
        {
            var (n, e, u) = Basis();
            var x = (sx - Width / 2) * MetersPerPixel;
            var y = (Height / 2 - sy) * MetersPerPixel;
            var rho = Math.Sqrt(x * x + y * y);
            if (rho < 1e-9)
            {
                return n;
            }
            var c = rho / Radius;
            if (c >= Math.PI)
            {
                return null;
            }
            var (s, co) = Math.SinCos(c);
            return new UnitVector(co * n.X + s * (x / rho * e.X + y / rho * u.X), co * n.Y + s * (x / rho * e.Y + y / rho * u.Y),
                co * n.Z + s * (x / rho * e.Z + y / rho * u.Z));
        }
        var k = PixelsPerDegree;
        var lat = CenterLatitude + (Height / 2 - sy) / k;
        if (Math.Abs(lat) > 90)
        {
            return null;
        }
        var lon = CenterLongitude + (sx - Width / 2) / (k * Math.Cos(CenterLatitude * Deg));
        return ToVector(lat, lon);
    }

    /// <summary>Déplace la vue de (dx, dy) pixels : le point sous la souris la suit.</summary>
    public void Pan(double dx, double dy)
    {
        if (IsAzimuthal)
        {
            if (Unproject(Width / 2 - dx, Height / 2 - dy) is { } p)
            {
                (CenterLatitude, CenterLongitude) = ToLatLon(p.X, p.Y, p.Z);
            }
        }
        else
        {
            var k = PixelsPerDegree;
            CenterLatitude += dy / k;
            CenterLongitude = Wrap(CenterLongitude - dx / (k * Math.Cos(CenterLatitude * Deg)));
        }
        Clamp();
    }

    /// <summary>Change l'échelle d'un facteur (plus petit que 1 : zoom avant) en gardant fixe le point sous (ax, ay).</summary>
    public void Zoom(double factor, double ax, double ay)
    {
        var anchor = Unproject(ax, ay);
        MetersPerPixel = Math.Clamp(MetersPerPixel * factor, MinMetersPerPixel, MaxMetersPerPixel);
        Clamp();
        if (anchor is { } p)
        {
            // le point visé est ramené sous la souris ; sur la sphère le déplacement n'est pas linéaire, d'où quelques passes
            for (var i = 0; i < 8 && Project(p, out var x, out var y); i++)
            {
                if (Math.Abs(ax - x) < 1e-7 && Math.Abs(ay - y) < 1e-7)
                {
                    break;
                }
                Pan(ax - x, ay - y);
            }
        }
    }

    /// <summary>Distance au sol entre deux points de la sphère unité, en mètres (arc de grand cercle au rayon de la planète).</summary>
    public double Distance(UnitVector a, UnitVector b) => Radius * Math.Acos(Math.Clamp(Dot(a, b), -1, 1));

    private (double Lat, double Lon) _basisKey = (double.NaN, double.NaN);
    private (UnitVector N, UnitVector E, UnitVector U) _basis;

    /// <summary>Repère local du centre (gardé tant que le centre ne bouge pas : la projection de milliers d'amas le réutilise).</summary>
    private (UnitVector N, UnitVector E, UnitVector U) Basis()
    {
        if (_basisKey.Lat.Equals(CenterLatitude) && _basisKey.Lon.Equals(CenterLongitude))
        {
            return _basis;
        }
        _basisKey = (CenterLatitude, CenterLongitude);
        _basis = ComputeBasis();
        return _basis;
    }

    private (UnitVector N, UnitVector E, UnitVector U) ComputeBasis()
    {
        var n = ToVector(CenterLatitude, CenterLongitude);
        var (so, co) = Math.SinCos(CenterLongitude * Deg);
        var (sa, ca) = Math.SinCos(CenterLatitude * Deg);
        var e = new UnitVector(-so, co, 0);
        var u = new UnitVector(-sa * co, -sa * so, ca);
        return (n, e, u);
    }

    private void Clamp()
    {
        MetersPerPixel = Math.Clamp(MetersPerPixel, MinMetersPerPixel, Math.Max(MinMetersPerPixel, MaxMetersPerPixel));
        if (!IsAzimuthal)
        {
            // vue lointaine : les pôles restent dans la vue, sans la dépasser
            var halfHeightDeg = Height / 2 / PixelsPerDegree;
            var limit = Math.Max(0, 90 - halfHeightDeg);
            CenterLatitude = Math.Clamp(CenterLatitude, -limit, limit);
        }
        else
        {
            CenterLatitude = Math.Clamp(CenterLatitude, -90, 90);
        }
    }

    private static double Dot(UnitVector a, UnitVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Angle ramené à [−180, 180[.</summary>
    public static double Wrap(double deg) => deg - 360 * Math.Floor((deg + 180) / 360);
}

/// <summary>Amas dessiné sur la carte : position sur la sphère unité, couleur du minerai (ARGB), rochers prévus.</summary>
public sealed record PlanetMapMark(UnitVector Point, uint Color, int Rocks, PlanetMapCluster Cluster);

/// <summary>Cible de l'écran carte : un amas ou un lieu, avec sa position dans le repère de la planète (m).</summary>
public sealed record PlanetMapTarget(string Name, double X, double Y, double Z, PlanetMapCluster? Cluster, PlanetMapPlace? Place)
{
    public UnitVector Point
    {
        get
        {
            var r = Math.Sqrt(X * X + Y * Y + Z * Z);
            return new UnitVector(X / r, Y / r, Z / r);
        }
    }
}
