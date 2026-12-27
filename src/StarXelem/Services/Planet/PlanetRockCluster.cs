namespace StarXelem.Services.Planet;

/// <summary>Amas : les rochers d'une même cellule.</summary>
/// <param name="X">Position dans le repère de la planète, en mètres : moyenne des directions des rochers × (rayon + altitude moyenne).</param>
/// <param name="BiggestModelSize">Taille du plus gros modèle, en mètres.</param>
/// <param name="SlopeDeg">Pente la plus forte des rochers, en degrés.</param>
public sealed record PlanetRockCluster(
    byte Face, int Cx, int Cy, double X, double Y, double Z, double Altitude, int Rocks, double BiggestModelSize, double SlopeDeg, double DrawRatio,
    double MinWeight, double Latitude, double Longitude)
{
    /// <summary>
    /// Regroupe des rochers en amas, un par cellule : position = moyenne des directions × (rayon + altitude moyenne), plus gros modèle, pente la plus forte.
    /// </summary>
    public static PlanetRockCluster[] Group(PlanetRockPlacement placement, IEnumerable<PlanetRock> rocks) =>
        [.. rocks.GroupBy(r => (r.Face, r.Cx, r.Cy)).Select(g => FromCell(placement, g))];

    /// <summary>Amas formé par les rochers d'une même cellule (au moins un).</summary>
    public static PlanetRockCluster FromCell(PlanetRockPlacement placement, IEnumerable<PlanetRock> rocks)
    {
        var terrain = placement.Terrain;
        double x = 0, y = 0, z = 0, altitude = 0, biggest = 0, slope = 0, minWeight = double.MaxValue;
        var count = 0;
        var last = default(PlanetRock);
        foreach (var rock in rocks)
        {
            var direction = terrain.CubeToSphere(rock.Face, rock.U, rock.V);
            x += direction.X;
            y += direction.Y;
            z += direction.Z;
            altitude += rock.Altitude;
            biggest = Math.Max(biggest, placement.Model(rock.Model).Asset.Size);
            slope = Math.Max(slope, rock.SlopeDeg);
            minWeight = Math.Min(minWeight, rock.Weight);
            last = rock;
            count++;
        }
        var length = PlanetMath.Length(x, y, z);
        altitude /= count;
        var scale = (terrain.Radius + altitude) / length;
        return new PlanetRockCluster(last.Face, last.Cx, last.Cy, x * scale, y * scale, z * scale, altitude, count, biggest, slope, last.DrawRatio, minWeight,
            Math.Asin(z / length) * 180 / Math.PI, Math.Atan2(y, x) * 180 / Math.PI);
    }
}
