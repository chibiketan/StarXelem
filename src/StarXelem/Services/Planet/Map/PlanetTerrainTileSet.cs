using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Tuiles d'un calque du terrain, gardées en mémoire seulement. Le calcul, en arrière-plan, donne une valeur par pixel ; la couleur n'est posée qu'au
/// dessin, d'après une table : changer de zone ou d'étiquette ne recalcule rien.
/// </summary>
/// <remarks>Les images sont créées, lues et libérées par le fil qui dessine ; les fils de calcul ne touchent qu'aux valeurs.</remarks>
internal sealed class PlanetTerrainTileSet : IDisposable
{
    /// <summary>Clé de l'image de la planète entière, en latitude et longitude comme celle de <see cref="PlanetMapTiles"/>.</summary>
    public static readonly PlanetTileKey Global = new(0, -1, 0, 0);

    private const int MemoryTiles = 150;

    private readonly RowReader _read;
    private readonly Action _ready;
    private readonly ILogger? _logger;
    private readonly ConcurrentDictionary<PlanetTileKey, Tile> _tiles = new();
    private readonly ConcurrentQueue<PlanetTileKey> _order = new();
    private readonly ConcurrentDictionary<PlanetTileKey, byte> _pending = new();
    private readonly SemaphoreSlim _worker = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private volatile HashSet<PlanetTileKey> _wanted = [];

    /// <param name="maxLevel">Niveau le plus fin calculé ; au-delà, la carte agrandit une partie de ces tuiles.</param>
    /// <param name="read">Lit une ligne de pixels d'une tuile ; appelé par plusieurs fils à la fois.</param>
    /// <param name="ready">Une tuile est prête ; appelé hors du fil de l'interface.</param>
    public PlanetTerrainTileSet(int maxLevel, RowReader read, Action ready, ILogger? logger)
    {
        MaxLevel = maxLevel;
        _read = read;
        _ready = ready;
        _logger = logger;
    }

    public delegate void RowReader(PlanetTileKey key, int y, Span<ushort> row);

    public int MaxLevel { get; }

    public static (int Width, int Height) SizeOf(PlanetTileKey key) =>
        key == Global ? (PlanetMapTiles.GlobalWidth, PlanetMapTiles.GlobalHeight) : (PlanetMapTiles.TilePixels, PlanetMapTiles.TilePixels);

    /// <summary>Image d'une tuile déjà calculée, aux couleurs de la table (valeur du pixel → BGRA prémultiplié), sinon null.</summary>
    public SKImage? Get(PlanetTileKey key, int[] colors)
    {
        if (!_tiles.TryGetValue(key, out var tile))
        {
            return null;
        }
        if (tile.Colors != colors)
        {
            tile.Image?.Dispose();
            tile.Image = Paint(tile.Values, SizeOf(key), colors);
            tile.Colors = colors;
        }
        return tile.Image;
    }

    /// <summary>Demande les tuiles de la vue ; les autres demandes sont abandonnées, même commencées.</summary>
    public void Request(IReadOnlyCollection<PlanetTileKey> keys)
    {
        _wanted = keys.ToHashSet();
        foreach (var key in keys)
        {
            if (!_tiles.ContainsKey(key) && _pending.TryAdd(key, 0))
            {
                _ = Task.Run(() => ProduceAsync(key), _cts.Token);
            }
        }
        var guard = _order.Count;
        while (_tiles.Count > MemoryTiles && guard-- > 0 && _order.TryDequeue(out var old))
        {
            if (_wanted.Contains(old))
            {
                _order.Enqueue(old);
            }
            else if (_tiles.TryRemove(old, out var tile))
            {
                tile.Image?.Dispose();
            }
        }
    }

    /// <summary>Le calque n'est plus affiché : abandonne les calculs et libère la mémoire.</summary>
    public void Clear()
    {
        _wanted = [];
        _order.Clear();
        foreach (var key in _tiles.Keys)
        {
            if (_tiles.TryRemove(key, out var tile))
            {
                tile.Image?.Dispose();
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        Clear();
    }

    private async Task ProduceAsync(PlanetTileKey key)
    {
        try
        {
            // une tuile à la fois : chacune occupe déjà tous les cœurs
            await _worker.WaitAsync(_cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        var done = false;
        try
        {
            if (Read(key) is { } values)
            {
                _tiles[key] = new Tile(values);
                _order.Enqueue(key);
                done = true;
            }
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Calque du terrain : tuile {Key} impossible à calculer", key);
            // pas de nouvel essai : la même erreur reviendrait à chaque dessin
            _tiles[key] = new Tile(new ushort[SizeOf(key).Width * SizeOf(key).Height]);
            _order.Enqueue(key);
        }
        finally
        {
            _pending.TryRemove(key, out _);
            _worker.Release();
        }
        // abandonnée puis redemandée entre-temps : Request l'a ignorée, la carte la redemandera en se redessinant
        if ((done || _wanted.Contains(key)) && !_cts.IsCancellationRequested)
        {
            _ready();
        }
    }

    /// <summary>Valeurs de la tuile, ou null si elle a quitté la vue pendant le calcul.</summary>
    private ushort[]? Read(PlanetTileKey key)
    {
        bool Abandoned() => _cts.IsCancellationRequested || !_wanted.Contains(key);
        if (Abandoned())
        {
            return null;
        }
        var (width, height) = SizeOf(key);
        var values = new ushort[width * height];
        // un cœur est laissé à l'interface
        var result = Parallel.For(0, height, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, (y, state) =>
        {
            if (Abandoned())
            {
                state.Stop();
                return;
            }
            _read(key, y, values.AsSpan(y * width, width));
        });
        return result.IsCompleted ? values : null;
    }

    private static SKImage Paint(ushort[] values, (int Width, int Height) size, int[] colors)
    {
        var pixels = new int[values.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = colors[values[i]];
        }
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        return SKImage.FromPixelCopy(info, MemoryMarshal.AsBytes(pixels.AsSpan()), info.RowBytes);
    }

    private sealed class Tile(ushort[] values)
    {
        public ushort[] Values { get; } = values;

        public SKImage? Image { get; set; }

        public int[]? Colors { get; set; }
    }
}
