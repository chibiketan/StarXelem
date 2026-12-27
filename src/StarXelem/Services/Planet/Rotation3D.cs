namespace StarXelem.Services.Planet;

/// <summary>Quaternion en double précision (w, x, y, z), sans normalisation.</summary>
internal readonly record struct Rotation3D(double W, double X, double Y, double Z)
{
    public static readonly Rotation3D Identity = new(1, 0, 0, 0);

    public static Rotation3D operator *(Rotation3D a, Rotation3D b) => new(
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W);

    /// <summary>v + 2·u × (u × v + w·v), avec u = (x, y, z).</summary>
    public Vector3D Rotate(Vector3D v)
    {
        var cx = Y * v.Z - Z * v.Y + W * v.X;
        var cy = Z * v.X - X * v.Z + W * v.Y;
        var cz = X * v.Y - Y * v.X + W * v.Z;
        return new Vector3D(v.X + 2 * (Y * cz - Z * cy), v.Y + 2 * (Z * cx - X * cz), v.Z + 2 * (X * cy - Y * cx));
    }
}
