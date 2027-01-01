using static StarXelem.Services.Planet.PlanetMath;

namespace StarXelem.Services.Planet;

/// <summary>
/// Échantillonnage d'une position : coordonnées sur la carte globale, quatre voisins pondérés (lissage quintique) et coordonnées
/// des textures d'écosystème (projection équirectangulaire <c>a</c> et stéréographique <c>b</c>, mélangées selon <c>t</c>).
/// </summary>
public readonly struct TerrainContext
{
    public double U { get; init; }
    public double V { get; init; }
    public int Iv0 { get; init; }
    public int Iv1 { get; init; }
    public int Iu0 { get; init; }
    public int Iu1 { get; init; }
    public double Wx { get; init; }
    public double Wy { get; init; }
    public double T { get; init; }
    public float A0 { get; init; }
    public float A1 { get; init; }
    public float B0 { get; init; }
    public float B1 { get; init; }
}

/// <summary>
/// Calcul du terrain d'une planète V5 en un point : taille d'affleurement, épaisseur du sol, altitude, pente, couche intermédiaire.
/// </summary>
/// <remarks>
/// Les calculs restent en double, sauf là où l'arrondi du jeu se voit : <see cref="GameUv"/>, les coordonnées des textures d'écosystème
/// (<see cref="Context"/>) et <see cref="Hash3"/>. Comme le jeu, la classe lit le terrain de deux façons : <see cref="Context"/> pour les cellules et le
/// centre des régions, <see cref="PointContext"/> et <see cref="GroundPoint"/> pour les rochers et les étiquettes de biome.
/// </remarks>
public sealed class PlanetTerrain
{
    /// <summary>Répétition de la couche intermédiaire sur la projection stéréographique.</summary>
    internal const double MediumRepeat = 31250.0;

    /// <summary>Échelle des textures d'écosystème sur la projection stéréographique, par rapport à la projection équirectangulaire.</summary>
    private const float StereoScale = 1.11f;

    /// <summary>Poids des huit textures <c>soil_01_*</c> par jeu de sol (sable, argile) : plat ×4, moyen ×2, raide ×2.</summary>
    private static readonly double[][] MediumWeights = [[10, .75, .5, .25, 1, 1, 1, 1], [6, 2, 1, 1.5, 1, 1, 1, 1]];

    /// <summary>
    /// Échelle du relief des huit textures <c>soil_01_*_displ</c> (<c>mediumLayerHeightScales</c> des <c>.soiltextureset</c>), la même pour les deux jeux de sol.
    /// </summary>
    private static readonly double[] MediumReliefScales = [.123, .225, .377, .227, .194, .316, .258, .364];

    /// <summary>Amplitude du relief de la couche intermédiaire pour une échelle de 1, en mètres (<c>0x142a5e6b0</c>).</summary>
    public const double MediumReliefAmplitude = 20;

    private static readonly int[] CategoryStart = [0, 4, 6];
    private static readonly int[] CategoryCount = [4, 2, 2];

    private readonly PlanetTerrainData _d;
    private readonly double _radius;
    private readonly float _repeatU;
    private readonly float _repeatV;
    private readonly double _scaleH;
    private readonly double _localSlopeStep;
    private readonly double _globalSlopeStep;
    private readonly double[,][] _cumulative;

    public PlanetTerrain(PlanetTerrainData data)
    {
        _d = data;
        _radius = data.Ale.TerrainRadius;
        var fractal = (float)data.Ale.FractalScale;
        _repeatU = 1f / ((float)PlanetTerrainData.GlobalWidth / PlanetTerrainData.GlobalHeight * fractal);
        _repeatV = 1f / fractal;
        _scaleH = data.Ale.ScaleH;
        Grid = new PlanetGrid(_radius);
        _localSlopeStep = Grid.MediumTileSize * .02;
        _globalSlopeStep = 2 * Math.PI * _radius / PlanetTerrainData.GlobalWidth;

        // seuils cumulés de chaque catégorie de pente, 9 pour les emplacements inutilisés
        _cumulative = new double[MediumWeights.Length, 3][];
        for (var s = 0; s < MediumWeights.Length; s++)
        {
            for (var cat = 0; cat < 3; cat++)
            {
                var w = MediumWeights[s].AsSpan(CategoryStart[cat], CategoryCount[cat]);
                var sum = 0.0;
                foreach (var x in w)
                {
                    sum += x;
                }
                var cu = new double[4];
                var acc = 0.0;
                for (var j = 0; j < 4; j++)
                {
                    if (j < w.Length)
                    {
                        acc += w[j];
                        cu[j] = acc / sum;
                    }
                    else
                    {
                        cu[j] = 9;
                    }
                }
                _cumulative[s, cat] = cu;
            }
        }
    }

    public PlanetTerrainData Data => _d;

    public double Radius => _radius;

    /// <summary>Cellules et tuiles des faces du cube.</summary>
    public PlanetGrid Grid { get; }

    // ------------------------------------------------------------------ géométrie

    /// <summary>Point de la sphère unité à la position (u, v) d'une face du cube, en mètres (<see cref="UnitVector.FromCube"/>).</summary>
    public UnitVector CubeToSphere(int face, double u, double v) => UnitVector.FromCube(face, u, v, _radius);

    /// <summary>Point de la sphère unité au centre d'une cellule.</summary>
    public UnitVector CellCenter(int face, int cx, int cy)
    {
        var (u, v) = Grid.CellCenter(cx, cy);
        return CubeToSphere(face, u, v);
    }

    /// <summary>Point de la sphère unité au coin de la tuile de 122 m qui contient une cellule.</summary>
    public UnitVector TileCorner(int face, int cx, int cy)
    {
        var (u, v) = Grid.TileCorner(cx, cy);
        return CubeToSphere(face, u, v);
    }

    /// <summary>
    /// Pixel des cartes de géologie et de sol (2048 × 1024) : <c>(y, x)</c>. Le jeu prend le pixel le plus proche (<c>0x1428f4910</c>,
    /// <c>0x142ac8290</c> : reste ≥ 0,5 → pixel suivant), vérifié en jeu le 2026-12-23 sur un amas d'or.
    /// </summary>
    public static (int Y, int X) ZonePixel(UnitVector p)
    {
        var (u, v) = GameUv(p);
        var x = (int)Math.Floor(u * PlanetTerrainData.ZoneWidth + .5) & (PlanetTerrainData.ZoneWidth - 1);
        var y = Math.Clamp((int)Math.Floor(v * PlanetTerrainData.ZoneHeight + .5), 0, PlanetTerrainData.ZoneHeight - 1);
        return (y, x);
    }

    /// <summary>
    /// Index dans la carte des terres (<see cref="PlanetTerrainData.Land"/>), au pixel inférieur : cette carte est calculée par StarXelem,
    /// chaque pixel y couvre les 2 × 2 altitudes qui commencent à son coin.
    /// </summary>
    public static int LandIndex(UnitVector p)
    {
        var (u, v) = GameUv(p);
        var x = (int)(u * PlanetTerrainData.ZoneWidth) & (PlanetTerrainData.ZoneWidth - 1);
        var y = Math.Clamp((int)(v * PlanetTerrainData.ZoneHeight), 0, PlanetTerrainData.ZoneHeight - 1);
        return y * PlanetTerrainData.ZoneWidth + x;
    }

    /// <summary>Index du pixel des cartes de géologie et de sol (<c>y * 2048 + x</c>).</summary>
    public static int ZoneIndex(UnitVector p)
    {
        var (y, x) = ZonePixel(p);
        return y * PlanetTerrainData.ZoneWidth + x;
    }

    /// <summary>Projection stéréographique.</summary>
    public static (double X, double Y) Stereo(UnitVector p)
    {
        var z = Math.Abs(p.Z) + 1;
        return (p.X / z * .5 + .5, p.Y / z * .5 + .5);
    }

    /// <summary>
    /// Coordonnées d'un point sur les cartes de la planète (longitude et latitude ramenées à 0-1), calculées comme le jeu
    /// (<c>0x1429d5090</c>, LIVE 5.0.205.33738) : en simple précision, avec des polynômes à la place d'atan2 et d'asin.
    /// </summary>
    /// <remarks>
    /// L'écart avec les formules exactes atteint 76 m du nord au sud. Il faut le reproduire : sous 23° de latitude, les textures
    /// d'écosystème sont lues avec ces coordonnées, et les formules exactes donnaient environ 64 % d'amas faux.
    /// </remarks>
    public static (double U, double V) GameUv(UnitVector p)
    {
        var z = Math.Clamp((float)p.Z, -1f, 1f);
        var a = Math.Abs(z);
        var acos = MathF.Sqrt(1f - a) * (((0.0747737f - a * 0.0188236f) * a - 0.2125329f) * a + 1.5707964f);
        var v = 0.5f - (1.5707964f - acos) * (z / (a + 1e-37f)) / 3.1415927f;

        var x = (float)-p.X;
        var y = (float)-p.Y;
        var max = Math.Max(Math.Abs(x), Math.Abs(y));
        var t = Math.Min(Math.Abs(x), Math.Abs(y)) * (max != 0 ? 1f / max : 1f);
        var s = t * t;
        var atan = ((((((s * 0.008006907f - 0.037442997f) * s + 0.0843541f) * s - 0.13512176f) * s + 0.1988732f) * s - 0.33327013f) * s + 0.9999994f) * t;
        if (Math.Abs(x) < Math.Abs(y))
        {
            atan = 1.5707964f - atan;
        }
        if (x < 0)
        {
            atan = 3.1415927f - atan;
        }
        if (y < 0)
        {
            atan = -atan;
        }
        return (Frac(atan / 6.2831855f + 0.5f), v);
    }

    private static double Quintic(double t) => ((6 * t - 15) * t + 10) * t * t * t;

    /// <summary>Contexte d'échantillonnage d'un point.</summary>
    /// <remarks>
    /// Les coordonnées des textures d'écosystème suivent le jeu (<c>0x1428f5be0</c>) : en simple précision et sans les ramener entre 0 et 1, ce qui les
    /// arrondit au huitième ou au quart de pixel.
    /// </remarks>
    public TerrainContext Context(UnitVector p)
    {
        var (u, v) = GameUv(p);
        var (sx, sy) = Stereo(p);
        const int width = PlanetTerrainData.GlobalWidth;
        const int height = PlanetTerrainData.GlobalHeight;
        return CreateContext(p, u, v,
            Math.Abs(width * (float)u * _repeatU * 2f),
            Math.Abs(height * (float)v * _repeatV),
            (float)Math.Abs(width * sx * _repeatU) * StereoScale,
            (float)Math.Abs(height * sy * _repeatV) * StereoScale);
    }

    /// <summary>Contexte d'échantillonnage d'un point d'apparition : même lecture que <see cref="Context"/>, sans l'arrondi des coordonnées.</summary>
    /// <remarks>
    /// Le jeu reçoit alors aussi la direction du point en double (<c>0x142ae2400</c>) : il calcule les coordonnées des textures d'écosystème en double et
    /// n'en arrondit que la partie décimale (<c>0x142a7b940</c>). Les cellules et le centre des régions passent par <see cref="Context"/>.
    /// </remarks>
    public TerrainContext PointContext(UnitVector p)
    {
        var (u, v) = PreciseUv(p);
        var (sx, sy) = Stereo(p);
        var scaleU = (double)_repeatU * PlanetTerrainData.GlobalWidth;
        var scaleV = (double)_repeatV * PlanetTerrainData.GlobalHeight;
        return CreateContext(p, (float)u, (float)v,
            (float)Frac(u * 2 * scaleU),
            (float)Frac(v * scaleV),
            (float)Frac(scaleU * sx * StereoScale),
            (float)Frac(scaleV * sy * StereoScale));
    }

    /// <summary>Coordonnées équirectangulaires du jeu en double (<c>0x142a75400</c>) : mêmes formules approchées que <see cref="GameUv"/>.</summary>
    private static (double U, double V) PreciseUv(UnitVector p)
    {
        const double pi = 3.1415927f;
        const double halfPi = 1.5707964f;
        var a = Math.Min(Math.Abs(p.Z), 1);
        var acos = Math.Sqrt(1 - a) * (((0.0747737f - a * 0.0188236f) * a - 0.2125329f) * a + halfPi);
        var v = .5 - (halfPi - acos) * Math.Sign(p.Z) / pi;

        var x = Math.Abs(p.X);
        var y = Math.Abs(p.Y);
        var max = Math.Max(x, y);
        var t = max == 0 ? 0 : Math.Min(x, y) / max;
        var s = t * t;
        var atan = ((((((s * 0.008006907f - 0.037442997f) * s + 0.0843541f) * s - 0.13512176f) * s + 0.1988732f) * s - 0.33327013f) * s + 0.9999994f) * t;
        if (x < y)
        {
            atan = halfPi - atan;
        }
        if (p.X > 0)
        {
            atan = pi - atan;
        }
        if (p.Y > 0)
        {
            atan = -atan;
        }
        return (atan / 6.2831855f + .5, v);
    }

    private static TerrainContext CreateContext(UnitVector p, double u, double v, float a0, float a1, float b0, float b1)
    {
        const int width = PlanetTerrainData.GlobalWidth;
        const int height = PlanetTerrainData.GlobalHeight;
        var fx = u * width;
        var fy = v * height;
        var iu = (int)Math.Floor(fx);
        var iv = Math.Clamp((int)Math.Floor(fy), 0, height - 1);
        var wx = Quintic(fx - iu);
        var wy = Quintic(Math.Clamp(fy - iv, 0, 1));
        iu &= width - 1;
        return new TerrainContext
        {
            U = u,
            V = v,
            Iv0 = iv,
            Iv1 = Math.Min(iv + 1, height - 1),
            Iu0 = iu,
            Iu1 = (iu + 1) & (width - 1),
            Wx = wx,
            Wy = wy,
            T = Math.Clamp(10 * p.Z * p.Z - 1.5, 0, 1),
            A0 = a0,
            A1 = a1,
            B0 = b0,
            B1 = b1,
        };
    }

    // ------------------------------------------------------------------ textures d'écosystème

    private interface ITex
    {
        double Get(int eco, int index);
    }

    private readonly struct UShortTex(ushort[][] t) : ITex
    {
        public double Get(int eco, int index) => t[eco][index];
    }

    /// <summary>Lecture bilinéaire répétée, avec poids arrondis au 1/256 si <paramref name="dec"/> ≠ 0.</summary>
    private static double Sample<TTex>(TTex tex, int n, int e, float uu, float vv, float dec) where TTex : ITex
    {
        var x = uu * n - dec;
        var y = vv * n - dec;
        var ix = (int)MathF.Floor(x);
        var iy = (int)MathF.Floor(y);
        double fx = x - ix;
        double fy = y - iy;
        if (dec != 0)
        {
            fx = RoundWeight(fx);
            fy = RoundWeight(fy);
        }
        var m = n - 1;
        ix &= m;
        iy &= m;
        var jx = (ix + 1) & m;
        var jy = (iy + 1) & m;
        return Bilinear(tex.Get(e, iy * n + ix), tex.Get(e, iy * n + jx), tex.Get(e, jy * n + ix), tex.Get(e, jy * n + jx), fx, fy);
    }

    /// <summary>Mélange des quatre écosystèmes voisins.</summary>
    private double Blend<TTex>(TTex tex, int n, in TerrainContext c, float dec) where TTex : ITex
    {
        var r = 0.0;
        r = r + Corner(tex, n, c, c.Iv0, c.Iu0, (1 - c.Wy) * (1 - c.Wx), dec);
        r = r + Corner(tex, n, c, c.Iv0, c.Iu1, (1 - c.Wy) * c.Wx, dec);
        r = r + Corner(tex, n, c, c.Iv1, c.Iu0, c.Wy * (1 - c.Wx), dec);
        r = r + Corner(tex, n, c, c.Iv1, c.Iu1, c.Wy * c.Wx, dec);
        return r;
    }

    private double Corner<TTex>(TTex tex, int n, in TerrainContext c, int iv, int iu, double w, float dec) where TTex : ITex
    {
        var k = iv * _d.Ale.SplatWidth + iu;
        int e = _d.Ale.EcoIndex[k];
        int o = _d.Ale.RandomOffset[k];
        var ox = (o & 15) / 16f;
        var oy = (o >> 4) / 16f;
        return w * ((1 - c.T) * Sample(tex, n, e, c.A0 + ox, c.A1 + oy, dec) + c.T * Sample(tex, n, e, c.B0 + ox, c.B1 + oy, dec));
    }

    /// <summary>Taille d'affleurement de la roche, de 0 à 1.</summary>
    public double Aggregate(in TerrainContext c) => Blend(new UShortTex(_d.EcoAggregate), _d.EcoDataSize, c, .5f) / 65535;

    /// <summary>Sol local brut (<c>melange(B, c, .5)</c>), de 0 à 255.</summary>
    public double LocalSoilRaw(in TerrainContext c) => Blend(new UShortTex(_d.EcoSoil), _d.EcoDataSize, c, .5f) / 257;

    /// <summary>Quantité de sol globale, de 0 à 1.</summary>
    /// <remarks>
    /// Le jeu (<c>0x1428f47d0</c>) ajoute un demi-pixel de la carte d'altitude, deux fois plus fine, avant la lecture bilinéaire : la carte est lue un
    /// quart de pixel plus loin qu'au demi-pixel habituel, et les poids sont arrondis au 1/256. Sans ce décalage (760 m à l'équateur), un amas de trois
    /// sadaryx vu en jeu manquait (2027-01-01).
    /// </remarks>
    public double GlobalSoil(in TerrainContext c)
    {
        const int w = PlanetTerrainData.ZoneWidth;
        const int h = PlanetTerrainData.ZoneHeight;
        var t = _d.SoilAmount;
        var x = (c.U + .5 / PlanetTerrainData.GlobalWidth) * w - .5;
        var y = (c.V + .5 / PlanetTerrainData.GlobalHeight) * h - .5;
        var ix = (int)Math.Floor(x);
        var iy = (int)Math.Floor(y);
        var fx = RoundWeight(x - ix);
        var fy = RoundWeight(y - iy);
        double Pixel(int row, int column) => t[Math.Clamp(row, 0, h - 1) * w + (((column % w) + w) % w)];
        return Bilinear(Pixel(iy, ix), Pixel(iy, ix + 1), Pixel(iy + 1, ix), Pixel(iy + 1, ix + 1), fx, fy) / 65535;
    }

    /// <summary>Épaisseur du sol, en mètres (de 0 à 2).</summary>
    public double SoilDepth(in TerrainContext c) => Math.Clamp(2 * (LocalSoilRaw(c) / 255 - .5) + GlobalSoil(c), 0, 1) * 2.0;

    /// <summary>Altitude locale de l'écosystème, en mètres (±1 000).</summary>
    public double LocalAltitude(in TerrainContext c) => (Blend(new UShortTex(_d.EcoElevation), _d.EcoElevationSize, c, 0) / 65535 - .5) * 2000;

    /// <summary>Altitude de la carte globale, en mètres.</summary>
    public double GlobalAltitude(in TerrainContext c) => (RawGlobalElevation(c.U, c.V) / 65535 - .5) * _scaleH;

    /// <summary>Altitude brute de la carte globale (0 à 65 535) aux coordonnées de <see cref="GameUv"/>.</summary>
    public double RawGlobalElevation(double u, double v)
    {
        const int width = PlanetTerrainData.GlobalWidth;
        const int height = PlanetTerrainData.GlobalHeight;
        var elevation = _d.GlobalElevation;
        var x = u * width;
        var y = v * height;
        var ix = (int)Math.Floor(x);
        var iy = Math.Clamp((int)Math.Floor(y), 0, height - 1);
        double Pixel(int row, int column) => elevation[Math.Min(row, height - 1) * width + (column & (width - 1))];
        return Bilinear(Pixel(iy, ix), Pixel(iy, ix + 1), Pixel(iy + 1, ix), Pixel(iy + 1, ix + 1), x - ix, y - iy);
    }

    /// <summary>Altitude totale, en mètres.</summary>
    public double Altitude(UnitVector p)
    {
        var c = Context(p);
        return GlobalAltitude(c) + LocalAltitude(c);
    }

    /// <summary>
    /// Pente approchée : 1 − cos(angle), par différences centrées à ±<paramref name="e"/> mètres sur la face du cube, sans le relief de la couche
    /// intermédiaire. Elle ne sert qu'aux variantes de la confiance ; le jeu mesure celle de <see cref="GroundPoint"/>.
    /// </summary>
    public double Slope(int face, double u, double v, double e = 2.0)
    {
        var pu1 = CubeToSphere(face, u + e, v);
        var pu0 = CubeToSphere(face, u - e, v);
        var pv1 = CubeToSphere(face, u, v + e);
        var pv0 = CubeToSphere(face, u, v - e);
        var a = Altitude(pu1) - Altitude(pu0);
        var b = Altitude(pv1) - Altitude(pv0);
        var du = Distance(pu0.X, pu0.Y, pu0.Z, pu1.X, pu1.Y, pu1.Z) * _radius;
        var dv = Distance(pv0.X, pv0.Y, pv0.Z, pv1.X, pv1.Y, pv1.Z) * _radius;
        return 1 - 1 / Math.Sqrt(1 + (a / du) * (a / du) + (b / dv) * (b / dv));
    }

    /// <summary>Altitude et inclinaison du sol à un point d'apparition, mesurées comme le jeu (<c>0x142ae2400 → 0x142ae4e40</c>).</summary>
    /// <remarks>
    /// Deux différences vers l'avant s'ajoutent : le terrain local et le relief de la couche intermédiaire sur 1,2 m, la carte d'altitude globale sur un de
    /// ses pixels (1,5 km).
    /// </remarks>
    public PlanetGroundPoint GroundPoint(int face, double u, double v, MediumTileCache? cache = null)
    {
        cache ??= new MediumTileCache(); // les trois mesures du relief lisent presque toujours les mêmes tuiles
        var p = CubeToSphere(face, u, v);
        var context = PointContext(p);
        var local = LocalAltitude(context) + MediumRelief(face, u, v, p, cache);
        var global = GlobalAltitude(context);

        // base du plan tangent donnée par la projection stéréographique
        var z = Math.Abs(p.Z) + 1;
        double x = p.X / z, y = p.Y / z;
        var k = 1 / (1 + x * x + y * y);
        var s = p.Z > 0 ? 1.0 : -1.0;
        var riseX = Rise(new UnitVector((1 + y * y - x * x) * k, -2 * x * y * k, -2 * x * k * s));
        var riseY = Rise(new UnitVector(-2 * x * y * k, (1 + x * x - y * y) * k, -2 * y * k * s));
        return new PlanetGroundPoint(global + local, riseX, riseY);

        double Rise(UnitVector axis)
        {
            var near = Move(axis, _localSlopeStep);
            var (nearU, nearV) = near.ToCube(face, _radius);
            var far = Context(Move(axis, _globalSlopeStep));
            return (LocalAltitude(PointContext(near)) + MediumRelief(face, nearU, nearV, near, cache) - local) / _localSlopeStep
                   + (GlobalAltitude(far) - global) / _globalSlopeStep;
        }

        UnitVector Move(UnitVector axis, double step) =>
            UnitVector.FromPosition(p.X * _radius + axis.X * step, p.Y * _radius + axis.Y * step, p.Z * _radius + axis.Z * step);
    }

    // ------------------------------------------------------------------ couche intermédiaire

    /// <summary>Hachage du shader, en simple précision.</summary>
    /// <remarks>
    /// L'ordre des additions est celui du jeu (<c>0x142a61130</c>, <c>0x142a3f30f</c>) : il change l'arrondi, qui décale la texture de la couche
    /// intermédiaire d'une fraction de pixel.
    /// </remarks>
    public static (double O1, double O2) Hash3(double x, double y)
    {
        static float F(float t) => t - MathF.Floor(t);
        var xf = (float)x;
        var yf = (float)y;
        var a = F(xf * .1031f);
        var b = F(yf * .103f);
        var c = F(xf * .0973f);
        const float k = 19.19f;
        var q = (c + k) * b + (b + k) * a + (a + k) * c;
        var o1 = (q + b + (q + a)) * (q + c);
        var o2 = (q + c + (q + a)) * (q + b);
        return (F(o1), F(o2));
    }

    /// <summary>
    /// Texture (0 à 7) et rotation (0 à 3) de la tuile <c>(ix, iy)</c> de la couche intermédiaire, de côté <paramref name="tm"/>
    /// (<see cref="PlanetGrid.MediumTileSize"/>, ou 32 m pour la confiance).
    /// </summary>
    public (int Layer, int Rotation) Tile(int face, double ix, double iy, double tm)
    {
        var q0 = CubeToSphere(face, ix * tm, iy * tm);
        var q1 = CubeToSphere(face, (ix + 1) * tm, iy * tm);
        var q2 = CubeToSphere(face, ix * tm, (iy + 1) * tm);
        var hh0 = Altitude(q0);
        var h0 = Math.Truncate(hh0);
        var h1 = Math.Truncate(Altitude(q1));
        var h2 = Math.Truncate(Altitude(q2));
        var s0 = Stereo(q0);
        var s1 = Stereo(q1);
        var s2 = Stereo(q2);
        double e1x = s1.X - s0.X, e1y = s1.Y - s0.Y, e2x = s2.X - s0.X, e2y = s2.Y - s0.Y;
        var n1 = Math.Sqrt(e1x * e1x + e1y * e1y);
        var n2 = Math.Sqrt(e2x * e2x + e2y * e2y);
        e1x /= n1;
        e1y /= n1;
        e2x /= n2;
        e2y /= n2;
        double d1 = h1 - h0, d2 = h2 - h0;
        var gx = e1x * d1 + e1y * d2;
        var gy = e2x * d1 + e2y * d2;
        var pt = Math.Max(Math.Abs(gx), Math.Abs(gy)) / tm;
        var soil = hh0 < 0 ? -1 : _d.Soil[ZoneIndex(q0)];
        var cat = pt <= .1 ? 0 : pt <= .25 ? 1 : 2;
        var (o1, o2) = Hash3(Math.Truncate(Math.Truncate(ix + .1 * 1.0) / 3), Math.Truncate(Math.Truncate(iy + .1) / 3));
        var m = Math.Abs(gx) < Math.Abs(gy) ? 1 : 0;
        var t = (m == 1 ? gy : gx) <= 0 ? 1 : 0;
        if (face >= 2)
        {
            t = 1 - t;
        }
        var rot = cat == 0 && soil >= 0 ? (int)Math.Floor(o2 * 3) : t * 2 - m + 1;
        var set = soil < 0 ? 0 : _d.Ale.SoilIdToSoilTexSetIndex[Math.Max(soil, 0)];
        var cu = _cumulative[set, cat];
        var n = CategoryCount[cat];
        var k = 0;
        for (var j = 0; j < 4; j++)
        {
            if (cu[j] <= o1 && j < n - 1)
            {
                k++;
            }
        }
        return (CategoryStart[cat] + k, rot);
    }

    /// <summary>Couche intermédiaire au point <c>(u, v)</c> de la face : somme pondérée des quatre tuiles voisines, moins 127,5.</summary>
    public double MediumLayer(int face, double u, double v, UnitVector p) => MediumLayer(face, u, v, p, Grid.MediumTileSize);

    /// <summary>Comme <see cref="MediumLayer(int, double, double, UnitVector)"/>, avec une taille de tuile donnée.</summary>
    /// <param name="cache">Tuiles déjà lues par ce fil : à donner quand les points demandés sont voisins.</param>
    public double MediumLayer(int face, double u, double v, UnitVector p, double tileSize, MediumTileCache? cache = null)
    {
        var (bu, bv) = MediumUv(p);
        var fx = u / tileSize;
        var fy = v / tileSize;
        var ix = Math.Floor(fx);
        var iy = Math.Floor(fy);
        fx -= ix;
        fy -= iy;
        var wx = Smooth(fx);
        var wy = Smooth(fy);
        var d = 0.0;
        d += MediumCorner(face, ix, iy, bu, bv, (1 - wx) * (1 - wy), tileSize, cache);
        d += MediumCorner(face, ix + 1, iy, bu, bv, wx * (1 - wy), tileSize, cache);
        d += MediumCorner(face, ix, iy + 1, bu, bv, (1 - wx) * wy, tileSize, cache);
        d += MediumCorner(face, ix + 1, iy + 1, bu, bv, wx * wy, tileSize, cache);
        return d - 127.5;
    }

    /// <summary>
    /// Altitude du sol avec le relief de la couche intermédiaire (±3,8 m au plus), que <see cref="Altitude"/> ne compte pas. Le jeu s'en sert pour placer
    /// la grille de <see cref="PlanetSpawnLattice"/>.
    /// </summary>
    public double AltitudeWithRelief(int face, double u, double v)
    {
        var p = CubeToSphere(face, u, v);
        return Altitude(p) + MediumRelief(face, u, v, p);
    }

    /// <summary>Relief de la couche intermédiaire, en mètres, à ajouter à l'altitude.</summary>
    public double MediumRelief(int face, double u, double v, UnitVector p, MediumTileCache? cache = null)
    {
        var (bu, bv) = MediumUv(p);
        var tileSize = Grid.MediumTileSize;
        var ix = Math.Floor(u / tileSize);
        var iy = Math.Floor(v / tileSize);
        var wx = Smooth(u / tileSize - ix);
        var wy = Smooth(v / tileSize - iy);
        var relief = ReliefCorner(face, ix, iy, bu, bv, (1 - wx) * (1 - wy), cache)
                     + ReliefCorner(face, ix + 1, iy, bu, bv, wx * (1 - wy), cache)
                     + ReliefCorner(face, ix, iy + 1, bu, bv, (1 - wx) * wy, cache)
                     + ReliefCorner(face, ix + 1, iy + 1, bu, bv, wx * wy, cache);
        return relief * MediumReliefAmplitude;
    }

    /// <summary>Position dans les textures de la couche intermédiaire, avant le décalage propre à chaque tuile.</summary>
    private static (double U, double V) MediumUv(UnitVector p)
    {
        var (sx, sy) = Stereo(p);
        return (Frac(.5 * MediumRepeat * sx), Frac(.5 * MediumRepeat * sy));
    }

    private double MediumCorner(int face, double jx, double jy, double bu, double bv, double w, double tileSize, MediumTileCache? cache)
    {
        if (w == 0)
        {
            // point au coin exact d'une tuile (étiquettes de biome) : trois coins sur quatre ne comptent pas
            return 0;
        }
        var (lay, rot) = cache?.Get(this, face, jx, jy, tileSize) ?? Tile(face, jx, jy, tileSize);
        var (xx, yy) = MediumCornerUv(jx, jy, bu, bv, rot);
        xx = xx * 1024 - .5;
        yy = yy * 1024 - .5;
        var i = (int)Math.Floor(xx);
        var j = (int)Math.Floor(yy);
        var gx = RoundWeight(xx - i);
        var gy = RoundWeight(yy - j);
        var i1 = (i + 1) & 1023;
        var j1 = (j + 1) & 1023;
        i &= 1023;
        j &= 1023;
        var l = _d.MediumLayers[lay];
        return w * Bilinear(l[j * 1024 + i], l[j * 1024 + i1], l[j1 * 1024 + i], l[j1 * 1024 + i1], gx, gy);
    }

    /// <summary>Relief d'une tuile voisine, à l'échelle de sa texture : lu au coin du pixel et sans arrondi du poids, contrairement à <see cref="MediumCorner"/>.</summary>
    private double ReliefCorner(int face, double jx, double jy, double bu, double bv, double w, MediumTileCache? cache)
    {
        if (w == 0)
        {
            return 0;
        }
        var (lay, rot) = cache?.Get(this, face, jx, jy, Grid.MediumTileSize) ?? Tile(face, jx, jy, Grid.MediumTileSize);
        var (xx, yy) = MediumCornerUv(jx, jy, bu, bv, rot);
        xx *= 1024;
        yy *= 1024;
        var i = (int)Math.Floor(xx);
        var j = (int)Math.Floor(yy);
        var i1 = (i + 1) & 1023;
        var j1 = (j + 1) & 1023;
        var l = _d.MediumReliefs[lay];
        var height = Bilinear(l[j * 1024 + i], l[j * 1024 + i1], l[j1 * 1024 + i], l[j1 * 1024 + i1], xx - i, yy - j) / 255;
        return w * (height - .5) * MediumReliefScales[lay];
    }

    /// <summary>Position, de 0 à 1, dans la texture d'une tuile de la couche intermédiaire : décalage tiré pour la tuile, puis quart de tour.</summary>
    private static (double X, double Y) MediumCornerUv(double jx, double jy, double bu, double bv, int rot)
    {
        var (o1, o2) = Hash3(Math.Truncate(jx * .5), Math.Truncate(jy * .5));
        var x = Frac(o1 * .5 + bu);
        var y = Frac(o2 * .5 + bv);
        var r0 = rot & 1;
        var r1 = rot >> 1;
        var s1 = (rot ^ r1) & 1;
        return (Frac((r0 != 0 ? y : x) * (s1 != 0 ? -1 : 1)), Frac((r0 != 0 ? x : y) * (r1 != 0 ? -1 : 1)));
    }

    /// <summary>Affleurement corrigé par la couche intermédiaire, qui ajoute au plus 0,25.</summary>
    /// <param name="offset">Décalage d'une variante du calcul (<see cref="PlanetRockVariant.AggregateOffset"/>).</param>
    public static double AddLayerToAggregate(double aggregate, double layer, double offset = 0) =>
        Math.Clamp(aggregate + .5 * Math.Clamp(layer, 0, 127) / 255 + offset, 0, 1);

    /// <summary>Épaisseur de sol corrigée par la couche intermédiaire, en mètres (de 0 à 2).</summary>
    public static double AddLayerToSoil(double soilDepth, double layer) => Math.Clamp(soilDepth / 2 + .1 * 257 * layer / 65535, 0, 1) * 2;
}
