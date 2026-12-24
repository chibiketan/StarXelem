using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace StarXelem.Services.Planet.Map;

/// <summary>Tuile du fond : un carré d'une face du cube de la planète, au niveau <see cref="Level"/> (2^niveau tuiles par côté).</summary>
public readonly record struct PlanetTileKey(int Face, int Level, int I, int J)
{
    /// <summary>Tuile du niveau au-dessus qui contient celle-ci.</summary>
    public PlanetTileKey Parent => new(Face, Level - 1, I >> 1, J >> 1);
}

/// <summary>
/// Fond de la carte : relief ombré (lumière du nord-ouest) et eau.
/// <list type="bullet">
/// <item>Vue lointaine : une image en latitude et longitude (<see cref="GlobalWidth"/> × <see cref="GlobalHeight"/>) tirée de la carte d'altitude globale.</item>
/// <item>Vue locale : des tuiles de 256 px sur les faces du cube ; l'altitude détaillée (globale et locale) est utilisée à partir du niveau
/// <see cref="DetailLevel"/>, soit des vues de moins de 50 km environ.</item>
/// </list>
/// Les images sont gardées en PNG dans le dossier de cache (un sous-dossier par version du jeu) et en mémoire (les <see cref="MemoryTiles"/> dernières).
/// </summary>
public sealed class PlanetMapTiles : IDisposable
{
    /// <summary>Côté d'une image de tuile, en pixels.</summary>
    public const int TilePixels = 256;

    public const int DetailLevel = 7;
    public const int MaxLevel = 13;
    public const int GlobalWidth = 4096;
    public const int GlobalHeight = 2048;
    private const int MemoryTiles = 400;

    /// <summary>Version du dessin, à augmenter quand le relief calculé change. 2 : latitude calculée comme le jeu (<see cref="PlanetTerrain.GameUv"/>).</summary>
    private const int CacheVersion = 2;

    private const int Workers = 2;

    /// <summary>Exagération du relief de la vue lointaine, pour que les reliefs de quelques kilomètres restent visibles à 1,6 km par pixel.</summary>
    private const double GlobalExaggeration = 6;

    private readonly PlanetMapData _data;
    private readonly ILogger? _logger;
    private readonly string _dir;
    private readonly ConcurrentDictionary<PlanetTileKey, SKImage> _memory = new();
    private readonly ConcurrentQueue<PlanetTileKey> _order = new();
    private readonly ConcurrentDictionary<PlanetTileKey, byte> _pending = new();
    private readonly SemaphoreSlim _workers = new(Workers, Workers);
    private readonly CancellationTokenSource _cts = new();
    private volatile HashSet<PlanetTileKey> _wanted = [];
    private volatile SKImage? _globalImage;
    private bool _globalRequested;

    /// <param name="cacheRoot">Dossier racine du cache ; les tuiles vont dans un sous-dossier de la version du jeu.</param>
    public PlanetMapTiles(PlanetMapData data, string cacheRoot, ILogger? logger = null)
    {
        _data = data;
        _logger = logger;
        var safe = string.Concat(data.GameVersion.Key.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        _dir = Path.Combine(cacheRoot, "nyx1", $"{safe}-{CacheVersion}");
    }

    /// <summary>Dossier de cache par défaut : <c>%LOCALAPPDATA%\StarXelem\tiles</c>.</summary>
    public static string DefaultCacheRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarXelem", "tiles");

    public PlanetMapData Data => _data;

    /// <summary>Une image vient d'être prête. Levé hors du fil de l'interface.</summary>
    public event EventHandler? ImageReady;

    /// <summary>Image de la vue lointaine, ou null tant qu'elle se prépare.</summary>
    public SKImage? GlobalImage
    {
        get
        {
            if (!_globalRequested)
            {
                _globalRequested = true;
                _ = Task.Run(PrepareGlobal, _cts.Token);
            }
            return _globalImage;
        }
    }

    /// <summary>Tuile déjà en mémoire.</summary>
    public SKImage? Get(PlanetTileKey key) => _memory.GetValueOrDefault(key);

    /// <summary>
    /// Libère les plus anciennes tuiles au-delà de <see cref="MemoryTiles"/>, sauf celles de la vue. À appeler depuis le fil qui dessine,
    /// pour ne jamais libérer une image en cours d'utilisation.
    /// </summary>
    public void Trim()
    {
        var guard = _order.Count;
        while (_memory.Count > MemoryTiles && guard-- > 0 && _order.TryDequeue(out var old))
        {
            if (_wanted.Contains(old))
            {
                _order.Enqueue(old);
            }
            else if (_memory.TryRemove(old, out var image))
            {
                image.Dispose();
            }
        }
    }

    /// <summary>Demande les tuiles de la vue (les autres demandes en attente sont abandonnées).</summary>
    public void Request(IReadOnlyCollection<PlanetTileKey> keys)
    {
        _wanted = keys.ToHashSet();
        foreach (var key in keys)
        {
            if (!_memory.ContainsKey(key) && _pending.TryAdd(key, 0))
            {
                _ = Task.Run(() => ProduceAsync(key), _cts.Token);
            }
        }
    }

    /// <summary>Face et position (u, v) sur la face, en mètres, d'un point de la sphère unité (inverse de <see cref="PlanetTerrain.CubeToSphere"/>).</summary>
    public static (int Face, double U, double V) FromVector(UnitVector p, double radius)
    {
        double ax = Math.Abs(p.X), ay = Math.Abs(p.Y), az = Math.Abs(p.Z);
        if (ax >= ay && ax >= az)
        {
            return (p.X >= 0 ? 0 : 1, p.Y / ax * radius, p.Z / ax * radius);
        }
        if (ay >= az)
        {
            return (p.Y >= 0 ? 2 : 3, p.X / ay * radius, p.Z / ay * radius);
        }
        return (p.Z >= 0 ? 4 : 5, p.X / az * radius, p.Y / az * radius);
    }

    /// <summary>Tuile du niveau indiqué qui contient (u, v).</summary>
    public static PlanetTileKey KeyAt(int face, double u, double v, int level, double radius)
    {
        var n = 1 << level;
        var size = 2 * radius / n;
        return new PlanetTileKey(face, level, Math.Clamp((int)Math.Floor((u + radius) / size), 0, n - 1), Math.Clamp((int)Math.Floor((v + radius) / size), 0, n - 1));
    }

    /// <summary>Niveau des tuiles pour une échelle : au centre d'une face, une tuile occupe entre 256 et 512 pixels à l'écran.</summary>
    public static int LevelFor(double metersPerPixel, double radius) =>
        Math.Clamp((int)Math.Floor(Math.Log2(2 * radius / TilePixels / Math.Max(metersPerPixel, 1e-3))), 0, MaxLevel);

    public void Dispose()
    {
        _cts.Cancel();
        foreach (var b in _memory.Values)
        {
            b.Dispose();
        }
        _memory.Clear();
        _globalImage?.Dispose();
    }

    private async Task ProduceAsync(PlanetTileKey key)
    {
        await _workers.WaitAsync(_cts.Token).ConfigureAwait(false);
        var abandoned = false;
        try
        {
            if (!_wanted.Contains(key) || _cts.IsCancellationRequested)
            {
                abandoned = true;
                return;
            }
            var path = Path.Combine(_dir, key.Level.ToString(), key.Face.ToString(), $"{key.I}_{key.J}.png");
            var image = File.Exists(path) ? Decode(path) : null;
            if (image is null)
            {
                using var bmp = Render(key);
                Save(bmp, path);
                image = SKImage.FromBitmap(bmp);
            }
            _memory[key] = image;
            _order.Enqueue(key);
            ImageReady?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Tuile {Key} de la carte impossible à préparer", key);
        }
        finally
        {
            _pending.TryRemove(key, out _);
            _workers.Release();
            if (abandoned && _wanted.Contains(key))
            {
                // redemandée entre l'abandon et la ligne du dessus, donc ignorée par Request : la carte la redemandera en se redessinant
                ImageReady?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Garde une image dans le cache du disque, qui est facultatif : en cas d'échec, elle sera recalculée au prochain démarrage.</summary>
    private void Save(SKBitmap bmp, string path)
    {
        // écrite à côté puis renommée : un arrêt en cours d'écriture ne laisse pas d'image tronquée
        var temporary = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100))
            using (var file = File.Create(temporary))
            {
                data.SaveTo(file);
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(e, "Image de la carte non gardée sur le disque : {Path}", path);
        }
    }

    /// <summary>Tuile du cube : altitude sur une grille de 258 × 258 points (bordure comprise), ombrage et eau.</summary>
    internal SKBitmap Render(PlanetTileKey key)
    {
        var terrain = _data.Terrain;
        var r = terrain.Radius;
        var size = 2 * r / (1 << key.Level);
        var step = size / TilePixels;
        var u0 = -r + key.I * size;
        var v0 = -r + key.J * size;
        const int n = TilePixels + 2;
        var pts = new UnitVector[n * n];
        var alt = new double[n * n];
        var detail = key.Level >= DetailLevel;
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var p = terrain.CubeToSphere(key.Face, u0 + (x - .5) * step, v0 + (y - .5) * step);
                pts[y * n + x] = p;
                var c = terrain.Context(p);
                alt[y * n + x] = detail ? terrain.GlobalAltitude(c) + terrain.LocalAltitude(c) : terrain.GlobalAltitude(c);
            }
        }
        var bmp = new SKBitmap(TilePixels, TilePixels, SKColorType.Bgra8888, SKAlphaType.Premul);
        var pixels = new int[TilePixels * TilePixels];
        var exaggeration = detail ? 1.0 : GlobalExaggeration;
        for (var y = 0; y < TilePixels; y++)
        {
            for (var x = 0; x < TilePixels; x++)
            {
                var i = (y + 1) * n + x + 1;
                var p = pts[i];
                var shade = Shade(p, pts[i - 1], pts[i + 1], pts[i - n], pts[i + n], alt[i - 1], alt[i + 1], alt[i - n], alt[i + n], r, exaggeration);
                pixels[y * TilePixels + x] = Color(shade, _data.IsWater(p), alt[i]);
            }
        }
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bmp.GetPixels(), pixels.Length);
        return bmp;
    }

    private static SKImage? Decode(string path)
    {
        using var encoded = SKImage.FromEncodedData(path);
        return encoded?.ToRasterImage(true);
    }

    private void PrepareGlobal()
    {
        try
        {
            var path = Path.Combine(_dir, "global.png");
            _globalImage = (File.Exists(path) ? Decode(path) : null) ?? BuildGlobal(path);
            ImageReady?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception e)
        {
            _logger?.LogError(e, "Fond de la carte impossible à préparer");
        }
    }

    private SKImage BuildGlobal(string path)
    {
        var terrain = _data.Terrain;
        var r = terrain.Radius;
        var el = terrain.Data.GlobalElevation;
        var scaleH = terrain.Data.Ale.ScaleH;
        double A(int x, int y) => (el[Math.Clamp(y, 0, GlobalHeight - 1) * GlobalWidth + (x & (GlobalWidth - 1))] / 65535.0 - .5) * scaleH;
        UnitVector P(int x, int y) => PlanetMapView.ToVector(90 - (y + .5) * 180.0 / GlobalHeight, (x + .5) * 360.0 / GlobalWidth);
        var pixels = new int[GlobalWidth * GlobalHeight];
        Parallel.For(0, GlobalHeight, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, y =>
        {
            for (var x = 0; x < GlobalWidth; x++)
            {
                var p = P(x, y);
                var shade = Shade(p, P(x - 1, y), P(x + 1, y), P(x, y - 1), P(x, y + 1), A(x - 1, y), A(x + 1, y), A(x, y - 1), A(x, y + 1), r, GlobalExaggeration);
                pixels[y * GlobalWidth + x] = Color(shade, _data.IsWater(p), A(x, y));
            }
        });
        using var bmp = new SKBitmap(GlobalWidth, GlobalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bmp.GetPixels(), pixels.Length);
        Save(bmp, path);
        return SKImage.FromBitmap(bmp);
    }

    /// <summary>
    /// Ombrage : produit scalaire de la normale du sol (différences centrées entre les quatre voisins) et d'une lumière venant du nord-ouest,
    /// à 45° de hauteur. 0 : face à l'ombre, 1 : face à la lumière ; 0,7 environ sur un sol plat.
    /// </summary>
    internal static double Shade(UnitVector p, UnitVector w, UnitVector e, UnitVector s, UnitVector n, double hw, double he, double hs, double hn,
        double radius, double exaggeration)
    {
        static (double, double, double) Surface(UnitVector q, double h, double radius, double ex) =>
            (q.X * (radius + h * ex), q.Y * (radius + h * ex), q.Z * (radius + h * ex));
        var (ax, ay, az) = Surface(e, he, radius, exaggeration);
        var (bx, by, bz) = Surface(w, hw, radius, exaggeration);
        var (cx, cy, cz) = Surface(n, hn, radius, exaggeration);
        var (dx, dy, dz) = Surface(s, hs, radius, exaggeration);
        double ux = ax - bx, uy = ay - by, uz = az - bz;
        double vx = cx - dx, vy = cy - dy, vz = cz - dz;
        var nx = uy * vz - uz * vy;
        var ny = uz * vx - ux * vz;
        var nz = ux * vy - uy * vx;
        var len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (len < 1e-12)
        {
            return .7;
        }
        nx /= len;
        ny /= len;
        nz /= len;
        // la normale doit sortir de la planète (l'ordre des voisins dépend de la face)
        if (nx * p.X + ny * p.Y + nz * p.Z < 0)
        {
            nx = -nx;
            ny = -ny;
            nz = -nz;
        }
        // repère local : haut, nord, ouest
        var hor = Math.Sqrt(p.X * p.X + p.Y * p.Y);
        double northX, northY, northZ, westX, westY;
        if (hor < 1e-9)
        {
            northX = 1;
            northY = 0;
            northZ = 0;
            westX = 0;
            westY = 1;
        }
        else
        {
            northX = -p.Z * p.X / hor;
            northY = -p.Z * p.Y / hor;
            northZ = hor;
            westX = p.Y / hor;
            westY = -p.X / hor;
        }
        const double c = 0.70710678118654752;
        var lx = c * p.X + c * c * (northX + westX);
        var ly = c * p.Y + c * c * (northY + westY);
        var lz = c * p.Z + c * c * northZ;
        return Math.Clamp(nx * lx + ny * ly + nz * lz, 0, 1);
    }

    /// <summary>Couleur d'un pixel (BGRA prémultiplié, opaque) : gris bleuté sur terre, bleu nuit sur l'eau, plus clair sur les hauteurs.</summary>
    internal static int Color(double shade, bool water, double altitude)
    {
        double r, g, b;
        if (water)
        {
            var t = .55 + .45 * shade;
            (r, g, b) = (13 * t + 4, 28 * t + 6, 43 * t + 10);
        }
        else
        {
            var lift = Math.Clamp(altitude / 6000, -.2, .3);
            var t = Math.Clamp(.15 + .85 * shade + lift * .3, 0, 1.15);
            (r, g, b) = (30 + 62 * t, 34 + 64 * t, 42 + 66 * t);
        }
        static uint C(double v) => (uint)Math.Clamp((int)v, 0, 255);
        return unchecked((int)(0xFF000000u | (C(r) << 16) | (C(g) << 8) | C(b)));
    }
}
