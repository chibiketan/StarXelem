using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Planet.Points;

/// <summary>Points de l'utilisateur dans un fichier JSON du dossier de données local.</summary>
/// <remarks>
/// Le fichier est relu avant chaque changement, puis remplacé d'un coup : une panne pendant l'écriture laisse l'ancien. Un fichier illisible est renommé,
/// jamais supprimé.
/// </remarks>
public sealed class PlanetUserPointStore : IPlanetUserPointStore
{
    /// <summary>Version de la structure du fichier.</summary>
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _path;
    private readonly ILogger<PlanetUserPointStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public PlanetUserPointStore(ILogger<PlanetUserPointStore> logger)
        : this(logger, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarXelem", "map-points.json"))
    {
    }

    public PlanetUserPointStore(ILogger<PlanetUserPointStore> logger, string path)
    {
        _logger = logger;
        _path = path;
    }

    public string? SetAsideFile { get; private set; }

    public async Task<IReadOnlyList<PlanetUserPoint>> LoadAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await ReadAsync().ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    public Task<IReadOnlyList<PlanetUserPoint>> SaveAsync(PlanetUserPoint point) => UpdateAsync(points => With(points, point));

    public Task<IReadOnlyList<PlanetUserPoint>> DeleteAsync(Guid id) => UpdateAsync(points => points.Where(p => p.Id != id).ToList());

    /// <summary>Liste avec ce point : à sa place s'il existe déjà, sinon à la fin.</summary>
    internal static List<PlanetUserPoint> With(IReadOnlyList<PlanetUserPoint> points, PlanetUserPoint point) =>
        points.Any(p => p.Id == point.Id) ? points.Select(p => p.Id == point.Id ? point : p).ToList() : [.. points, point];

    private async Task<IReadOnlyList<PlanetUserPoint>> UpdateAsync(Func<IReadOnlyList<PlanetUserPoint>, List<PlanetUserPoint>> change)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var points = change(await ReadAsync().ConfigureAwait(false));
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(new PointFile(FileVersion, points), Options)).ConfigureAwait(false);
            File.Move(temporary, _path, overwrite: true);
            return points;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<PlanetUserPoint>> ReadAsync()
    {
        if (!File.Exists(_path))
        {
            return [];
        }
        var bytes = await File.ReadAllBytesAsync(_path).ConfigureAwait(false);
        PointFile? file = null;
        try
        {
            file = JsonSerializer.Deserialize<PointFile>(bytes, Options);
        }
        catch (JsonException e)
        {
            _logger.LogError(e, "Fichier des points de la carte illisible");
        }
        if (file?.Version > FileVersion)
        {
            throw new InvalidDataException("le fichier vient d'une version plus récente de StarXelem");
        }
        if (file?.Points is { } points && points.All(p => p is { Name: not null, Note: not null, Icon: not null, Color: not null }))
        {
            return points;
        }
        var aside = $"{_path}.illisible-{DateTime.Now:yyyyMMdd-HHmmss}";
        File.Move(_path, aside, overwrite: true);
        SetAsideFile = Path.GetFileName(aside);
        _logger.LogError("Fichier des points de la carte mis de côté : {Path}", aside);
        return [];
    }

    private sealed record PointFile(int Version, IReadOnlyList<PlanetUserPoint>? Points);
}
