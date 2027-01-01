using SkiaSharp;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.Components.PlanetMap;

/// <summary>Fond de la carte : image globale de loin, tuiles du cube de près.</summary>
internal static class PlanetMapBackground
{
    /// <summary>Nombre de niveaux remontés pour remplacer une tuile absente par une tuile parente.</summary>
    private const int MaxTileFallback = 5;

    /// <summary>Dessine le fond de la vue et demande les tuiles qui manquent.</summary>
    public static void Draw(SKCanvas canvas, PlanetMapView view, PlanetMapTiles tiles)
    {
        if (!view.IsAzimuthal)
        {
            DrawGlobal(canvas, view, tiles);
            return;
        }
        var level = PlanetMapTiles.LevelFor(view.MetersPerPixel, view.Radius);
        var keys = VisibleTiles(view, level);
        tiles.Request(keys);
        // les tuiles absentes sont remplacées par l'image globale, puis par une tuile parente déjà en mémoire
        DrawGlobal(canvas, view, tiles);
        using var paint = new SKPaint { IsAntialias = false };
        DrawTiles(canvas, view, keys, tiles.Get, MaxTileFallback, SKFilterMode.Linear, paint);
        tiles.Trim();
    }

    /// <summary>Dessine le calque « Terrain » par-dessus le fond et demande les tuiles qui manquent.</summary>
    public static void DrawTerrain(SKCanvas canvas, PlanetMapView view, PlanetTerrainOverlay overlay, PlanetTerrainStyle style)
    {
        if (style.Zone == PlanetTerrainZoneKind.None)
        {
            overlay.ZoneTiles.Clear();
        }
        else
        {
            using var paint = new SKPaint { IsAntialias = false, BlendMode = SKBlendMode.Overlay };
            var colors = overlay.ZoneColors(style);
            if (view.IsAzimuthal)
            {
                DrawTerrainTiles(canvas, view, overlay.ZoneTiles, colors, SKFilterMode.Linear, paint);
            }
            else
            {
                overlay.ZoneTiles.Request([PlanetTerrainTileSet.Global]);
                if (overlay.ZoneTiles.Get(PlanetTerrainTileSet.Global, colors) is { } image)
                {
                    DrawGlobalImage(canvas, view, image, paint);
                }
            }
        }
        if (style.Tags == PlanetTerrainTags.None)
        {
            overlay.TagTiles.Clear();
        }
        else if (AreTagsVisible(view))
        {
            using var paint = new SKPaint { IsAntialias = false };
            // sans lissage : de près, chaque tuile de 122 m reste un carré net
            DrawTerrainTiles(canvas, view, overlay.TagTiles, overlay.TagColors(style.Tags), SKFilterMode.Nearest, paint);
        }
        else
        {
            // vue trop large : les tuiles déjà calculées sont gardées pour le prochain zoom
            overlay.TagTiles.Request([]);
        }
    }

    /// <summary>La vue est assez proche pour les étiquettes de biome.</summary>
    public static bool AreTagsVisible(PlanetMapView view) => view.ViewWidthMeters <= PlanetTerrainStyle.TagsMaxWidth;

    private static void DrawTerrainTiles(SKCanvas canvas, PlanetMapView view, PlanetTerrainTileSet tiles, int[] colors, SKFilterMode filter, SKPaint paint)
    {
        var level = PlanetMapTiles.LevelFor(view.MetersPerPixel, view.Radius);
        var keys = VisibleTiles(view, level);
        // au-delà du niveau le plus fin, la carte agrandit une partie de la tuile qui contient celle de la vue
        var beyond = Math.Max(0, level - tiles.MaxLevel);
        tiles.Request(keys.Select(k => new PlanetTileKey(k.Face, k.Level - beyond, k.I >> beyond, k.J >> beyond)).Distinct().ToList());
        DrawTiles(canvas, view, keys, key => tiles.Get(key, colors), beyond + MaxTileFallback, filter, paint);
    }

    /// <summary>Dessine les tuiles de la vue ; une tuile absente est remplacée par une partie d'une tuile parente, jusqu'à <paramref name="fallback"/> niveaux plus haut.</summary>
    private static void DrawTiles(SKCanvas canvas, PlanetMapView view, IReadOnlyList<PlanetTileKey> keys, Func<PlanetTileKey, SKImage?> get, int fallback, SKFilterMode filter,
        SKPaint paint)
    {
        foreach (var key in keys)
        {
            var source = key;
            SKImage? image = null;
            var sub = SKRect.Create(0, 0, PlanetMapTiles.TilePixels, PlanetMapTiles.TilePixels);
            for (var up = 0; up <= fallback && source.Level >= 0; up++)
            {
                image = get(source);
                if (image is not null)
                {
                    break;
                }
                if (source.Level == 0)
                {
                    break;
                }
                // sous-rectangle de la tuile parente
                var half = sub.Width / 2;
                var ox = (source.I & 1) * PlanetMapTiles.TilePixels / 2f + sub.Left / 2;
                var oy = (source.J & 1) * PlanetMapTiles.TilePixels / 2f + sub.Top / 2;
                sub = SKRect.Create(ox, oy, half, half);
                source = source.Parent;
            }
            if (image is not null)
            {
                DrawTile(canvas, view, paint, image, key, sub, filter);
            }
        }
    }

    private static void DrawGlobal(SKCanvas canvas, PlanetMapView view, PlanetMapTiles tiles)
    {
        var image = tiles.GlobalImage;
        if (image is null)
        {
            return;
        }
        if (view.IsAzimuthal)
        {
            DrawGlobalMesh(canvas, view, image);
            return;
        }
        using var paint = new SKPaint();
        DrawGlobalImage(canvas, view, image, paint);
    }

    /// <summary>Vue lointaine : image en latitude et longitude, répétée de part et d'autre.</summary>
    private static void DrawGlobalImage(SKCanvas canvas, PlanetMapView view, SKImage image, SKPaint paint)
    {
        // l'image couvre les longitudes 0 à 360° et les latitudes 90 à −90°
        view.ProjectLatLon(90, 0, out var x0, out var y0);
        view.ProjectLatLon(-90, 0, out _, out var y1);
        var k = (y1 - y0) / 180;
        var width = 360 * k * Math.Cos(view.CenterLatitude * Math.PI / 180);
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        for (var copy = -1; copy <= 1; copy++)
        {
            var left = x0 + copy * width;
            if (left > view.Width || left + width < 0)
            {
                continue;
            }
            canvas.DrawImage(image, SKRect.Create((float)left, (float)y0, (float)width, (float)(y1 - y0)), sampling, paint);
        }
    }

    /// <summary>Vue locale sans tuile : l'image globale, déformée par la projection, sur une grille de l'écran.</summary>
    private static void DrawGlobalMesh(SKCanvas canvas, PlanetMapView view, SKImage image)
    {
        const int nx = 16;
        const int ny = 12;
        var positions = new SKPoint[(nx + 1) * (ny + 1)];
        var texs = new SKPoint[positions.Length];
        double? lon0 = null;
        for (var j = 0; j <= ny; j++)
        {
            for (var i = 0; i <= nx; i++)
            {
                var sx = view.Width * i / nx;
                var sy = view.Height * j / ny;
                var p = view.Unproject(sx, sy) ?? new UnitVector(1, 0, 0);
                var (lat, lon) = PlanetMapView.ToLatLon(p.X, p.Y, p.Z);
                // longitudes continues sur la grille (pas de saut à ±180°)
                lon0 ??= lon;
                lon = lon0.Value + PlanetMapView.Wrap(lon - lon0.Value);
                positions[j * (nx + 1) + i] = new SKPoint((float)sx, (float)sy);
                texs[j * (nx + 1) + i] = new SKPoint((float)(PlanetMath.Frac(lon / 360) * image.Width), (float)((90 - lat) / 180 * image.Height));
            }
        }
        // un quadrilatère qui chevauche le méridien 0 de l'image aurait des coordonnées de texture qui sautent : il est dessiné à part
        using var paint = new SKPaint();
        using var shader = image.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        paint.Shader = shader;
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                var a = j * (nx + 1) + i;
                var idx = new[] { a, a + 1, a + nx + 1, a + nx + 2 };
                var t = idx.Select(q => texs[q]).ToArray();
                var minX = t.Min(q => q.X);
                for (var q = 0; q < 4; q++)
                {
                    if (t[q].X - minX > image.Width / 2f)
                    {
                        t[q].X -= image.Width;
                    }
                }
                using var v = SKVertices.CreateCopy(SKVertexMode.Triangles,
                    [positions[idx[0]], positions[idx[1]], positions[idx[2]], positions[idx[1]], positions[idx[3]], positions[idx[2]]],
                    [t[0], t[1], t[2], t[1], t[3], t[2]], null);
                canvas.DrawVertices(v, SKBlendMode.Modulate, paint);
            }
        }
    }

    /// <summary>Tuiles du niveau qui couvrent la vue : échantillonnage de l'écran tous les 48 px.</summary>
    private static List<PlanetTileKey> VisibleTiles(PlanetMapView view, int level)
    {
        var set = new HashSet<PlanetTileKey>();
        const double step = 48;
        for (var y = 0.0; y <= view.Height + step; y += step)
        {
            for (var x = 0.0; x <= view.Width + step; x += step)
            {
                if (view.Unproject(Math.Min(x, view.Width), Math.Min(y, view.Height)) is not { } p)
                {
                    continue;
                }
                var (face, u, v) = p.ToCube(view.Radius);
                set.Add(PlanetMapTiles.KeyAt(face, u, v, level, view.Radius));
            }
        }
        return [.. set];
    }

    /// <summary>Dessine une tuile du cube, déformée par la projection sur une grille de 8 × 8 quadrilatères.</summary>
    private static void DrawTile(SKCanvas canvas, PlanetMapView view, SKPaint paint, SKImage image, PlanetTileKey key, SKRect sub, SKFilterMode filter)
    {
        const int n = 8;
        var r = view.Radius;
        var size = 2 * r / (1 << key.Level);
        var u0 = -r + key.I * size;
        var v0 = -r + key.J * size;
        var positions = new SKPoint[(n + 1) * (n + 1)];
        var texs = new SKPoint[positions.Length];
        for (var j = 0; j <= n; j++)
        {
            for (var i = 0; i <= n; i++)
            {
                var p = UnitVector.FromCube(key.Face, u0 + size * i / n, v0 + size * j / n, r);
                if (!view.Project(p, out var sx, out var sy))
                {
                    return;
                }
                positions[j * (n + 1) + i] = new SKPoint((float)sx, (float)sy);
                texs[j * (n + 1) + i] = new SKPoint(sub.Left + sub.Width * i / n, sub.Top + sub.Height * j / n);
            }
        }
        var indices = new ushort[n * n * 6];
        var k = 0;
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var a = (ushort)(j * (n + 1) + i);
                indices[k++] = a;
                indices[k++] = (ushort)(a + 1);
                indices[k++] = (ushort)(a + n + 1);
                indices[k++] = (ushort)(a + 1);
                indices[k++] = (ushort)(a + n + 2);
                indices[k++] = (ushort)(a + n + 1);
            }
        }
        using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(filter));
        paint.Shader = shader;
        using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, positions, texs, null, indices);
        canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
        paint.Shader = null;
    }
}
