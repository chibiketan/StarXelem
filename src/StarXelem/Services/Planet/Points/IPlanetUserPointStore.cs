namespace StarXelem.Services.Planet.Points;

/// <summary>
/// Points de l'utilisateur, enregistrés à part des bases de StarXelem : elles sont refaites à chaque version, ces points ne peuvent pas l'être.
/// </summary>
/// <remarks>Chaque méthode lève une exception si le fichier ne peut être ni lu ni écrit ; il n'est alors pas modifié.</remarks>
public interface IPlanetUserPointStore
{
    /// <summary>Nom du fichier illisible mis de côté pendant la session, ou null.</summary>
    string? SetAsideFile { get; }

    Task<IReadOnlyList<PlanetUserPoint>> LoadAsync();

    /// <summary>Ajoute le point, ou remplace celui qui a le même identifiant ; renvoie la liste à jour.</summary>
    Task<IReadOnlyList<PlanetUserPoint>> SaveAsync(PlanetUserPoint point);

    /// <summary>Supprime un point ; renvoie la liste à jour.</summary>
    Task<IReadOnlyList<PlanetUserPoint>> DeleteAsync(Guid id);
}

/// <summary>Mode conception et tests : points en mémoire.</summary>
public sealed class DesignPlanetUserPointStore : IPlanetUserPointStore
{
    private List<PlanetUserPoint> _points = [];

    public string? SetAsideFile => null;

    public Task<IReadOnlyList<PlanetUserPoint>> LoadAsync() => Task.FromResult<IReadOnlyList<PlanetUserPoint>>(_points);

    public Task<IReadOnlyList<PlanetUserPoint>> SaveAsync(PlanetUserPoint point)
    {
        _points = PlanetUserPointStore.With(_points, point);
        return LoadAsync();
    }

    public Task<IReadOnlyList<PlanetUserPoint>> DeleteAsync(Guid id)
    {
        _points = _points.Where(p => p.Id != id).ToList();
        return LoadAsync();
    }
}
