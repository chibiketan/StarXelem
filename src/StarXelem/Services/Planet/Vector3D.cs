namespace StarXelem.Services.Planet;

/// <summary>Vecteur en double précision.</summary>
internal readonly record struct Vector3D(double X, double Y, double Z)
{
    public static Vector3D operator +(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public double Length => PlanetMath.Length(X, Y, Z);
}
