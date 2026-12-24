namespace StarXelem.Services.Planet;

/// <summary>
/// Règle de la roche nue (<c>0x142a4fc20 → 0x142ae2400 → 0x1429ecd30</c>) : compare, comme le shader du sol, les trois projections de la texture de
/// roche et le sol au point donné.
/// </summary>
public sealed class PlanetBareRockRule(PlanetTerrain terrain)
{
    /// <summary>La règle ne s'applique pas : le sol domine.</summary>
    public const sbyte NotTested = -1;

    /// <summary>Le sol l'emporte sur les trois faces de roche (0 à 2).</summary>
    public const sbyte Soil = 3;

    /// <summary>Taille de point sous laquelle un rocher reste permis sur sol.</summary>
    public const double MaxPointSizeOnSoil = 6.0;

    /// <summary>Demi-pas des différences centrées de la normale du sol, en mètres.</summary>
    private const double NormalStep = 2.0;

    /// <summary>Répétitions des textures de roche sur la projection stéréographique.</summary>
    private const double TextureRepeat = PlanetTerrain.MediumRepeat;

    /// <summary>Côté des textures de relief de la roche, en pixels.</summary>
    private const int TextureSize = 2048;

    /// <summary>Un rocher de ce type sur un point de cette taille est gardé par la règle.</summary>
    public static bool IsKept(sbyte type, double pointSize) => type == NotTested || (type == Soil && pointSize < MaxPointSizeOnSoil);

    /// <summary>Classe du point : <see cref="NotTested"/>, 0 à 2 pour une face de roche, <see cref="Soil"/> pour le sol.</summary>
    public sbyte Classify(int face, double u, double v)
    {
        var p = terrain.CubeToSphere(face, u, v);
        var c = terrain.Context(p);
        var globalSoil = Math.Clamp(terrain.GlobalSoil(c), 0, 1);
        var soil = terrain.LocalSoilRaw(c) / 255 - ((1 - globalSoil) * .65 + globalSoil * .25) + .5;
        var rockWeight = PlanetMath.Smooth((soil - .5) / -.175);
        rockWeight = Math.Floor(rockWeight * 255 + .5) / 255;
        if (soil > .5 || rockWeight <= 0)
        {
            return NotTested;
        }

        var altitude = terrain.GlobalAltitude(c) + terrain.LocalAltitude(c);
        var (sideX, sideY, top) = ProjectionWeights(p, GroundNormal(face, u, v, p));

        // coordonnées des textures : stéréographiques, et hauteur ondulée pour les deux projections de côté
        var (stereoX, stereoY) = PlanetTerrain.Stereo(p);
        var wave = Math.Sin(PlanetMath.Frac(stereoX * TextureRepeat / 40) * 2 * Math.PI) + Math.Sin(PlanetMath.Frac(stereoY * TextureRepeat / 40) * 2 * Math.PI)
                   + Math.Sin(altitude * .5 * .0125);
        var height = -(TextureRepeat * .5 * 160 / ((1 + Math.Abs(p.Z)) * 2 * terrain.Radius)) * (wave * 24 + altitude * .5) * .0125;
        var textureX = PlanetMath.Frac(stereoX * TextureRepeat / 2);
        var textureY = PlanetMath.Frac(stereoY * TextureRepeat / 2);
        double Score(double relief, double weight) => (relief - Math.Clamp(1 - 2 * weight, 0, 1) - .35 - (1 - rockWeight) * .5) * 10;
        var scoreX = Score(Read(terrain.Data.RockSide, textureY, height), sideX);
        var scoreY = Score(Read(terrain.Data.RockSide, textureX, height), sideY);
        var scoreTop = Score(Read(terrain.Data.RockTop, textureX, textureY), top);
        var soilScore = -Math.Clamp(rockWeight - .42, 0, 1) * 5;

        sbyte type = scoreX < scoreY ? (sbyte)1 : (sbyte)0;
        var best = Math.Max(scoreX, scoreY);
        if (best < scoreTop)
        {
            type = 2;
        }
        return Math.Max(best, scoreTop) < soilScore ? Soil : type;
    }

    /// <summary>Normale du sol, unitaire et tournée vers l'extérieur de la planète.</summary>
    private Vector3D GroundNormal(int face, double u, double v, UnitVector up)
    {
        var (ax, ay, az) = SurfaceStep(Surface(face, u + NormalStep, v), Surface(face, u - NormalStep, v));
        var (bx, by, bz) = SurfaceStep(Surface(face, u, v + NormalStep), Surface(face, u, v - NormalStep));
        double x = ay * bz - az * by, y = az * bx - ax * bz, z = ax * by - ay * bx;
        var length = PlanetMath.Length(x, y, z);
        x /= length;
        y /= length;
        z /= length;
        // l'ordre des voisins dépend de la face
        var outward = Math.Sign(x * up.X + y * up.Y + z * up.Z);
        return new Vector3D(x * outward, y * outward, z * outward);
    }

    private static Vector3D SurfaceStep(Vector3D to, Vector3D from) => new(to.X - from.X, to.Y - from.Y, to.Z - from.Z);

    private Vector3D Surface(int face, double u, double v)
    {
        var p = terrain.CubeToSphere(face, u, v);
        var r = terrain.Radius + terrain.Altitude(p);
        return new Vector3D(p.X * r, p.Y * r, p.Z * r);
    }

    /// <summary>Poids des trois projections de la texture (deux de côté, une du dessus), d'après la normale dans le repère stéréographique du point.</summary>
    private static (double SideX, double SideY, double Top) ProjectionWeights(UnitVector p, Vector3D normal)
    {
        var hemisphere = p.Z > 0 ? 1.0 : -1.0;
        var a = p.X / (Math.Abs(p.Z) + 1);
        var b = p.Y / (Math.Abs(p.Z) + 1);
        var k = 1 / (1 + a * a + b * b);
        var nx = ((1 + b * b - a * a) * normal.X - 2 * a * b * normal.Y - 2 * a * hemisphere * normal.Z) * k;
        var ny = ((1 + a * a - b * b) * normal.Y - 2 * a * b * normal.X - 2 * b * hemisphere * normal.Z) * k;
        var nz = (2 * b * normal.Y + 2 * a * normal.X + (1 - a * a - b * b) * hemisphere * normal.Z) * k * .75;

        // le jeu range la normale en projection octaédrique, sur 8 bits par axe
        var octahedral = 1 / (Math.Abs(nx) + Math.Abs(ny) + Math.Max(nz, 0));
        double Quantize(double t) => Math.Floor(Math.Clamp(t * octahedral * .5 + .5, 0, 1) * 255 + .5) / 255 * 2 - 1;
        var x = Quantize(nx);
        var y = Quantize(ny);
        var z = 1 - Math.Abs(x) - Math.Abs(y);
        double x2 = x * x, y2 = y * y, z2 = z * z;
        var length = PlanetMath.Length(x2, y2, z2);
        return (x2 / length, y2 / length, z2 / length);
    }

    /// <summary>Lecture bilinéaire répétée d'une texture de relief, poids arrondis au 1/256.</summary>
    private static double Read(float[] texture, double u, double v)
    {
        const int mask = TextureSize - 1;
        var x = PlanetMath.Frac(u) * TextureSize - .5;
        var y = PlanetMath.Frac(v) * TextureSize - .5;
        var column = (int)Math.Floor(x);
        var row = (int)Math.Floor(y);
        double Pixel(int r, int c) => texture[(r & mask) * TextureSize + (c & mask)];
        return PlanetMath.Bilinear(Pixel(row, column), Pixel(row, column + 1), Pixel(row + 1, column), Pixel(row + 1, column + 1),
            PlanetMath.RoundWeight(x - column), PlanetMath.RoundWeight(y - row));
    }
}
