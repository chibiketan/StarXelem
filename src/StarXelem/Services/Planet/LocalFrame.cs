namespace StarXelem.Services.Planet;

/// <summary>Repère local d'un point de la planète, vecteurs unitaires : <c>est = normalise(−y, x, 0)</c>, <c>nord = haut × est</c>. Vérifié en jeu.</summary>
public readonly record struct LocalFrame(UnitVector Up, UnitVector East, UnitVector North)
{
    /// <summary>Repère au point donné. Au pôle, où l'est n'est pas défini, on prend l'axe y.</summary>
    public static LocalFrame At(UnitVector up)
    {
        var horizontal = Math.Sqrt(up.Y * up.Y + up.X * up.X);
        var (ex, ey) = horizontal < 1e-12 ? (0d, 1d) : (-up.Y / horizontal, up.X / horizontal);
        return new LocalFrame(up, new UnitVector(ex, ey, 0), new UnitVector(-up.Z * ey, up.Z * ex, up.X * ey - up.Y * ex));
    }

    /// <summary>Repère à une latitude et une longitude, en degrés : au pôle, la longitude donne l'est.</summary>
    public static LocalFrame At(double latitude, double longitude)
    {
        var (sinLat, cosLat) = Math.SinCos(latitude * Math.PI / 180);
        var (sinLon, cosLon) = Math.SinCos(longitude * Math.PI / 180);
        return new LocalFrame(new UnitVector(cosLat * cosLon, cosLat * sinLon, sinLat), new UnitVector(-sinLon, cosLon, 0),
            new UnitVector(-sinLat * cosLon, -sinLat * sinLon, cosLat));
    }
}
