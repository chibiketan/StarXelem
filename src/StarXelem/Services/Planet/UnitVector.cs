namespace StarXelem.Services.Planet;

/// <summary>Point unitaire (direction depuis le centre de la planète).</summary>
public readonly record struct UnitVector(double X, double Y, double Z)
{
    /// <summary>Direction d'une position donnée depuis le centre de la planète (elle ne doit pas être au centre).</summary>
    public static UnitVector FromPosition(double x, double y, double z)
    {
        var length = PlanetMath.Length(x, y, z);
        return new UnitVector(x / length, y / length, z / length);
    }

    /// <summary>Point de la face <paramref name="face"/> du cube : (±R, u, v), (u, ±R, v) ou (u, v, ±R), ramené sur la sphère unité.</summary>
    public static UnitVector FromCube(int face, double u, double v, double radius)
    {
        var side = face % 2 == 0 ? radius : -radius;
        var axis = face / 2;
        var x = axis == 0 ? side : u;
        var y = axis == 0 ? u : axis == 1 ? side : v;
        var z = axis == 2 ? side : v;
        return FromPosition(x, y, z);
    }

    /// <summary>Face et position (u, v) sur la face, en mètres (inverse de <see cref="FromCube"/>).</summary>
    public (int Face, double U, double V) ToCube(double radius)
    {
        double ax = Math.Abs(X), ay = Math.Abs(Y), az = Math.Abs(Z);
        if (ax >= ay && ax >= az)
        {
            return (X >= 0 ? 0 : 1, Y / ax * radius, Z / ax * radius);
        }
        if (ay >= az)
        {
            return (Y >= 0 ? 2 : 3, X / ay * radius, Z / ay * radius);
        }
        return (Z >= 0 ? 4 : 5, X / az * radius, Y / az * radius);
    }

    /// <summary>Position (u, v) sur le plan d'une face donnée, en mètres, même si le point est juste au-delà de son bord.</summary>
    public (double U, double V) ToCube(int face, double radius)
    {
        var axis = face / 2;
        var scale = radius / Math.Abs(axis == 0 ? X : axis == 1 ? Y : Z);
        return ((axis == 0 ? Y : X) * scale, (axis == 2 ? Y : Z) * scale);
    }

    /// <summary>Produit scalaire.</summary>
    public double Dot(UnitVector other) => X * other.X + Y * other.Y + Z * other.Z;
}
