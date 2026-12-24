using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Position;

namespace StarXelem.Components;

/// <summary>
/// Carte d'une planète (maquette A v2, Documents/2026-12-21-maquettes-carte-nyx1.html) : fond tiré du p4k, lieux, zoom à la molette et déplacement
/// à la souris. Le fond est dessiné par SkiaSharp dans une image ; les lieux et la légende le sont par Avalonia, avec la police de la charte.
/// </summary>
public sealed class PlanetMapControl : Control
{
    public static readonly StyledProperty<PlanetMapTiles?> TilesProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetMapTiles?>(nameof(Tiles));

    public static readonly StyledProperty<IReadOnlyList<PlanetMapPlace>?> PlacesProperty =
        AvaloniaProperty.Register<PlanetMapControl, IReadOnlyList<PlanetMapPlace>?>(nameof(Places));

    public static readonly StyledProperty<PlanetMapCenterRequest?> CenterRequestProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetMapCenterRequest?>(nameof(CenterRequest));

    public static readonly StyledProperty<double> RadiusProperty =
        AvaloniaProperty.Register<PlanetMapControl, double>(nameof(Radius), 1_000_000);

    public static readonly StyledProperty<IReadOnlyList<PlanetMapMark>?> MarksProperty =
        AvaloniaProperty.Register<PlanetMapControl, IReadOnlyList<PlanetMapMark>?>(nameof(Marks));

    public static readonly StyledProperty<bool> ShowHubsProperty =
        AvaloniaProperty.Register<PlanetMapControl, bool>(nameof(ShowHubs), true);

    public static readonly StyledProperty<bool> ShowHiddenPlacesProperty =
        AvaloniaProperty.Register<PlanetMapControl, bool>(nameof(ShowHiddenPlaces));

    public static readonly StyledProperty<bool> ShowNoSheetPlacesProperty =
        AvaloniaProperty.Register<PlanetMapControl, bool>(nameof(ShowNoSheetPlaces));

    public static readonly StyledProperty<PlanetMapTarget?> TargetProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetMapTarget?>(nameof(Target));

    public static readonly StyledProperty<PlayerPosition?> PlayerProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlayerPosition?>(nameof(Player));

    public static readonly StyledProperty<IReadOnlyList<PlayerPosition>?> TrailProperty =
        AvaloniaProperty.Register<PlanetMapControl, IReadOnlyList<PlayerPosition>?>(nameof(Trail));

    public static readonly StyledProperty<IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>?> RocksProperty =
        AvaloniaProperty.Register<PlanetMapControl, IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>?>(nameof(Rocks));

    public static readonly StyledProperty<bool> ApplyRuleProperty =
        AvaloniaProperty.Register<PlanetMapControl, bool>(nameof(ApplyRule), true);

    /// <summary>Largeur de vue sous laquelle le quadrillage et les rochers un par un s'affichent.</summary>
    public const double DetailMaxWidth = 1000;

    /// <summary>Les rochers d'un amas remplacent son rond quand le plus gros atteint ce diamètre à l'écran, en pixels.</summary>
    private const double MinRockPixels = 10;

    /// <summary>Côté minimal d'un carreau du quadrillage, en pixels.</summary>
    private const double MinGridPixels = 80;

    private const double HubRadius = 4.5;

    /// <summary>Largeur de vue sous laquelle les lieux cachés et sans fiche s'affichent.</summary>
    private const double HiddenPlacesMaxWidth = 200_000;

    /// <summary>Au-delà de ce nombre d'amas dans la vue, ils sont dessinés en points de densité plutôt qu'en ronds.</summary>
    private const int MaxCircles = 2500;

    /// <summary>Au-delà de ce nombre de ronds, le nombre de rochers n'est pas écrit.</summary>
    private const int MaxCircleLabels = 600;

    private const double CircleRadius = 7;

    /// <summary>Rayon de l'anneau de la cible, en pixels (le rond du joueur est plus petit).</summary>
    private const double TargetRadius = 11;

    private const double MaxTileFallback = 5;

    private readonly Cursor _dragCursor = new(StandardCursorType.SizeAll);
    private readonly Cursor _handCursor = new(StandardCursorType.Hand);

    private PlanetMapView _view = new(1_000_000);

    /// <summary>Fond, quadrillage et amas, gardés d'un rendu à l'autre : le survol ne redessine que les textes, les lieux et la cible.</summary>
    private WriteableBitmap? _bitmap;

    /// <summary>État dont <see cref="_bitmap"/> a été tirée ; null quand une tuile vient d'arriver, pour la refaire.</summary>
    private ImageState? _imageState;

    /// <summary>Vue « planète entière » tant que l'utilisateur n'a ni zoomé ni déplacé la carte : elle suit la taille du contrôle.</summary>
    private bool _followWholePlanet = true;
    private Point? _dragFrom;
    private Point? _cursor;
    private PlanetMapPlace? _hoveredPlace;
    private PlanetMapMark? _hoveredMark;
    private bool _redrawPosted;
    private Point? _pressedAt;
    private bool _dragged;
    private int _lastVisibleCount = -1;

    /// <summary>Amas dessinés à la dernière image, avec leur position à l'écran (survol et clic).</summary>
    private readonly List<(double X, double Y, PlanetMapMark Mark)> _drawnMarks = [];

    /// <summary>Rochers dessinés un par un à la dernière image, avec leur rayon à l'écran.</summary>
    private readonly List<(double X, double Y, double Radius, PlanetMapMark Mark)> _drawnRocks = [];

    /// <summary>Amas dont les rochers sont dessinés un par un : leur rond et leur nombre sont masqués.</summary>
    private readonly HashSet<PlanetMapMark> _detailedMarks = new(ReferenceEqualityComparer.Instance);

    /// <summary>Amas déjà demandés par <see cref="RocksRequested"/>.</summary>
    private readonly HashSet<PlanetMapCellKey> _requestedRocks = [];

    /// <summary>Point fixe du quadrillage, pour qu'il suive le terrain quand la carte se déplace.</summary>
    private UnitVector? _gridAnchor;

    /// <summary>Les amas sont dessinés en ronds (et non en points de densité) à la dernière image.</summary>
    private bool _circles;

    static PlanetMapControl()
    {
        AffectsRender<PlanetMapControl>(TilesProperty, PlacesProperty, MarksProperty, ShowHubsProperty, ShowHiddenPlacesProperty, ShowNoSheetPlacesProperty,
            TargetProperty, PlayerProperty, TrailProperty, RocksProperty, ApplyRuleProperty);
        FocusableProperty.OverrideDefaultValue<PlanetMapControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<PlanetMapControl>(true);
    }

    /// <summary>Fond de carte, ou null tant que le p4k n'est pas lu (fond uni).</summary>
    public PlanetMapTiles? Tiles
    {
        get => GetValue(TilesProperty);
        set => SetValue(TilesProperty, value);
    }

    public IReadOnlyList<PlanetMapPlace>? Places
    {
        get => GetValue(PlacesProperty);
        set => SetValue(PlacesProperty, value);
    }

    /// <summary>Dernière demande de centrage : la vue s'y place dès qu'elle change.</summary>
    public PlanetMapCenterRequest? CenterRequest
    {
        get => GetValue(CenterRequestProperty);
        set => SetValue(CenterRequestProperty, value);
    }

    /// <summary>Rayon de la planète, en mètres.</summary>
    public double Radius
    {
        get => GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    /// <summary>Amas à dessiner (minerais cochés, filtres appliqués).</summary>
    public IReadOnlyList<PlanetMapMark>? Marks
    {
        get => GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    public bool ShowHubs
    {
        get => GetValue(ShowHubsProperty);
        set => SetValue(ShowHubsProperty, value);
    }

    /// <summary>Lieux cachés de la mobiGlas (avec une fiche de navigation), dessinés en vue régionale.</summary>
    public bool ShowHiddenPlaces
    {
        get => GetValue(ShowHiddenPlacesProperty);
        set => SetValue(ShowHiddenPlacesProperty, value);
    }

    /// <summary>Lieux sans fiche de navigation, dessinés en vue régionale.</summary>
    public bool ShowNoSheetPlaces
    {
        get => GetValue(ShowNoSheetPlacesProperty);
        set => SetValue(ShowNoSheetPlacesProperty, value);
    }

    /// <summary>Cible : anneau or, et trait pointillé depuis le joueur avec la distance et le cap.</summary>
    public PlanetMapTarget? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <summary>Dernière position du joueur (repère de la planète).</summary>
    public PlayerPosition? Player
    {
        get => GetValue(PlayerProperty);
        set => SetValue(PlayerProperty, value);
    }

    /// <summary>Positions précédentes du joueur, de la plus ancienne à la plus récente.</summary>
    public IReadOnlyList<PlayerPosition>? Trail
    {
        get => GetValue(TrailProperty);
        set => SetValue(TrailProperty, value);
    }

    /// <summary>Rochers des amas vus de près (réponse à <see cref="RocksRequested"/>) ; null efface aussi les demandes déjà faites.</summary>
    public IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>? Rocks
    {
        get => GetValue(RocksProperty);
        set => SetValue(RocksProperty, value);
    }

    /// <summary>Règle de la roche nue : masque les rochers qu'elle retire.</summary>
    public bool ApplyRule
    {
        get => GetValue(ApplyRuleProperty);
        set => SetValue(ApplyRuleProperty, value);
    }

    /// <summary>Amas de la vue dont il faut calculer les rochers (vue de moins de <see cref="DetailMaxWidth"/> m de large).</summary>
    public event EventHandler<IReadOnlyList<PlanetMapCluster>>? RocksRequested;

    /// <summary>Clic sans déplacement : l'amas (<see cref="PlanetMapMark"/>) ou le lieu (<see cref="PlanetMapPlace"/>) sous la souris, ou null.</summary>
    public event EventHandler<object?>? ItemClicked;

    /// <summary>Nombre d'amas dans la vue, après chaque image où il change.</summary>
    public event EventHandler<int>? VisibleCountChanged;

    /// <summary>Vue courante (lecture seule pour les tests et les écrans).</summary>
    public PlanetMapView View => _view;

    public void ZoomIn() => ZoomBy(1 / 1.6);

    public void ZoomOut() => ZoomBy(1.6);

    /// <summary>Revient à la planète entière.</summary>
    public void ShowWholePlanet()
    {
        _followWholePlanet = true;
        _view.ShowWholePlanet();
        InvalidateVisual();
    }

    private void ZoomBy(double factor)
    {
        _followWholePlanet = false;
        _view.Zoom(factor, _view.Width / 2, _view.Height / 2);
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TilesProperty)
        {
            if (change.OldValue is PlanetMapTiles old)
            {
                old.ImageReady -= OnImageReady;
            }
            if (change.NewValue is PlanetMapTiles tiles)
            {
                tiles.ImageReady += OnImageReady;
            }
        }
        else if (change.Property == CenterRequestProperty && change.NewValue is PlanetMapCenterRequest request)
        {
            if (request.IsWholePlanet)
            {
                ShowWholePlanet();
                return;
            }
            _followWholePlanet = false;
            // largeur nulle : garder le zoom, sans dépasser 60 km pour voir les amas
            _view.CenterOn(request.Latitude, request.Longitude, request.WidthMeters > 0 ? request.WidthMeters : Math.Min(_view.ViewWidthMeters, 60_000));
            InvalidateVisual();
        }
        else if (change.Property == RocksProperty && change.NewValue is null)
        {
            _requestedRocks.Clear();
        }
        else if (change.Property == RadiusProperty && Math.Abs(_view.Radius - Radius) > 1)
        {
            var old = _view;
            _view = new PlanetMapView(Radius);
            _view.Resize(old.Width, old.Height);
            _view.ShowWholePlanet();
            _followWholePlanet = true;
            InvalidateVisual();
        }
    }

    private void OnImageReady(object? sender, EventArgs e)
    {
        if (_redrawPosted)
        {
            return;
        }
        _redrawPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _redrawPosted = false;
            _imageState = null;
            InvalidateVisual();
        }, DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ souris

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragFrom = e.GetPosition(this);
            _pressedAt = _dragFrom;
            _dragged = false;
            e.Pointer.Capture(this);
            Cursor = _dragCursor;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _cursor = p;
        if (_dragFrom is { } from)
        {
            if (!_dragged && _pressedAt is { } start && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 4)
            {
                return;
            }
            _dragged = true;
            _followWholePlanet = false;
            _view.Pan(p.X - from.X, p.Y - from.Y);
            _dragFrom = p;
        }
        else
        {
            _hoveredMark = MarkAt(p);
            _hoveredPlace = _hoveredMark is null ? PlaceAt(p) : null;
            Cursor = _hoveredMark is not null || _hoveredPlace is not null ? _handCursor : Cursor.Default;
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var clicked = _dragFrom is not null && !_dragged;
        EndDrag();
        e.Pointer.Capture(null);
        if (clicked)
        {
            var p = e.GetPosition(this);
            object? item = (object?)MarkAt(p) ?? PlaceAt(p);
            ItemClicked?.Invoke(this, item);
        }
    }

    /// <summary>Capture perdue sans relâchement (Alt+Tab pendant un glissement) : la carte ne doit plus suivre la souris.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        _dragFrom = null;
        _pressedAt = null;
        Cursor = Cursor.Default;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        _hoveredPlace = null;
        _hoveredMark = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        _followWholePlanet = false;
        _view.Zoom(Math.Pow(1.25, -e.Delta.Y), p.X, p.Y);
        e.Handled = true;
        InvalidateVisual();
    }

    private PlanetMapMark? MarkAt(Point p)
    {
        PlanetMapMark? best = null;
        var bestD = double.MaxValue;
        foreach (var (x, y, radius, mark) in _drawnRocks)
        {
            var d = Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));
            if (d < Math.Max(radius, 5) + 2 && d < bestD)
            {
                bestD = d;
                best = mark;
            }
        }
        if (best is not null)
        {
            return best;
        }
        bestD = _circles ? CircleRadius + 3 : 5.0;
        foreach (var (x, y, mark) in _drawnMarks)
        {
            if (_detailedMarks.Contains(mark))
            {
                continue;
            }
            var d = Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));
            if (d < bestD)
            {
                bestD = d;
                best = mark;
            }
        }
        return best;
    }

    /// <summary>Le lieu est dessiné avec la vue et les couches actuelles.</summary>
    private bool IsPlaceShown(PlanetMapPlace place) =>
        place.IsHub ? ShowHubs
        : _view.IsAzimuthal && _view.ViewWidthMeters <= HiddenPlacesMaxWidth && (place.Kind.Length > 0 ? ShowHiddenPlaces : ShowNoSheetPlaces);

    private PlanetMapPlace? PlaceAt(Point p)
    {
        PlanetMapPlace? best = null;
        var bestD = 10.0;
        foreach (var place in Places ?? [])
        {
            if (!IsPlaceShown(place) || !ProjectPlace(place, out var x, out var y))
            {
                continue;
            }
            var d = Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));
            if (d < bestD)
            {
                bestD = d;
                best = place;
            }
        }
        return best;
    }

    private bool ProjectPlace(PlanetMapPlace place, out double x, out double y)
    {
        var r = Math.Sqrt(place.X * place.X + place.Y * place.Y + place.Z * place.Z);
        return _view.Project(new UnitVector(place.X / r, place.Y / r, place.Z / r), out x, out y)
               && x > -50 && y > -50 && x < _view.Width + 50 && y < _view.Height + 50;
    }

    // ------------------------------------------------------------------ dessin

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 2 || h < 2)
        {
            return;
        }
        _view.Resize(w, h);
        if (_followWholePlanet)
        {
            _view.ShowWholePlanet();
        }
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var size = new PixelSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)));
        var state = new ImageState(size, scale, w, h, _view.Radius, _view.CenterLatitude, _view.CenterLongitude, _view.MetersPerPixel, Tiles, Marks, Rocks, ApplyRule,
            ToSk(Brush("Sx.BackgroundBrush")), ToSk(Brush("Sx.TextBrush")));
        if (_bitmap is null || state != _imageState)
        {
            RedrawBitmap(size, scale);
            _imageState = state;
            RequestRocks();
            ReportVisibleCount();
        }
        // rectangle source en pixels : sans lui, une capture (RenderTargetBitmap à 96 ppp) collait l'image pixel pour pixel, agrandie de l'échelle de l'écran
        context.DrawImage(_bitmap, new Rect(0, 0, size.Width, size.Height), new Rect(0, 0, w, h));
        DrawMarkLabels(context);
        DrawPlaces(context);
        DrawTrailAndPlayer(context);
        DrawTarget(context);
        DrawHover(context);
        DrawInfo(context);
    }

    /// <summary>Refait l'image : fond, quadrillage et amas. Coûte jusqu'à 0,6 s quand tous les minerais sont affichés sur la planète entière.</summary>
    [MemberNotNull(nameof(_bitmap))]
    private void RedrawBitmap(PixelSize size, double scale)
    {
        if (_bitmap is null || _bitmap.PixelSize != size)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var fb = _bitmap.Lock();
        var info = new SKImageInfo(fb.Size.Width, fb.Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info, fb.Address, fb.RowBytes);
        var canvas = surface.Canvas;
        canvas.Clear(ToSk(Brush("Sx.BackgroundBrush")));
        canvas.Scale((float)scale);
        DrawBackground(canvas);
        DrawGrid(canvas);
        DrawMarks(canvas);
    }

    private void ReportVisibleCount()
    {
        var visible = _drawnMarks.Count(m => m.X >= -CircleRadius && m.Y >= -CircleRadius && m.X <= _view.Width + CircleRadius && m.Y <= _view.Height + CircleRadius);
        if (visible != _lastVisibleCount)
        {
            // après le dessin : un changement de liaison pendant le rendu est refusé par Avalonia
            _lastVisibleCount = visible;
            Dispatcher.UIThread.Post(() => VisibleCountChanged?.Invoke(this, visible), DispatcherPriority.Background);
        }
    }

    private void DrawBackground(SKCanvas canvas)
    {
        var tiles = Tiles;
        if (tiles is null)
        {
            return;
        }
        if (!_view.IsAzimuthal)
        {
            DrawGlobal(canvas, tiles);
            return;
        }
        var level = PlanetMapTiles.LevelFor(_view.MetersPerPixel, _view.Radius);
        var keys = VisibleTiles(level);
        tiles.Request(keys);
        // les tuiles absentes sont remplacées par l'image globale, puis par une tuile parente déjà en mémoire
        DrawGlobal(canvas, tiles);
        using var paint = new SKPaint { IsAntialias = false };
        foreach (var key in keys)
        {
            var source = key;
            SKImage? image = null;
            var sub = SKRect.Create(0, 0, PlanetMapTiles.TilePixels, PlanetMapTiles.TilePixels);
            for (var up = 0; up <= MaxTileFallback && source.Level >= 0; up++)
            {
                image = tiles.Get(source);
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
                DrawTile(canvas, paint, image, key, sub);
            }
        }
        tiles.Trim();
    }

    private void DrawGlobal(SKCanvas canvas, PlanetMapTiles tiles)
    {
        var image = tiles.GlobalImage;
        if (image is null)
        {
            return;
        }
        // l'image couvre les longitudes 0 à 360° et les latitudes 90 à −90°
        _view.ProjectLatLon(90, 0, out var x0, out var y0);
        _view.ProjectLatLon(-90, 0, out _, out var y1);
        var k = (y1 - y0) / 180;
        var width = 360 * k * Math.Cos(_view.CenterLatitude * Math.PI / 180);
        if (_view.IsAzimuthal)
        {
            DrawGlobalMesh(canvas, image);
            return;
        }
        using var paint = new SKPaint();
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        for (var copy = -1; copy <= 1; copy++)
        {
            var left = x0 + copy * width;
            if (left > _view.Width || left + width < 0)
            {
                continue;
            }
            canvas.DrawImage(image, SKRect.Create((float)left, (float)y0, (float)width, (float)(y1 - y0)), sampling, paint);
        }
    }

    /// <summary>Vue locale sans tuile : l'image globale, déformée par la projection, sur une grille de l'écran.</summary>
    private void DrawGlobalMesh(SKCanvas canvas, SKImage image)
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
                var sx = _view.Width * i / nx;
                var sy = _view.Height * j / ny;
                var p = _view.Unproject(sx, sy) ?? new UnitVector(1, 0, 0);
                var (lat, lon) = PlanetMapView.ToLatLon(p.X, p.Y, p.Z);
                // longitudes continues sur la grille (pas de saut à ±180°)
                lon0 ??= lon;
                lon = lon0.Value + PlanetMapView.Wrap(lon - lon0.Value);
                positions[j * (nx + 1) + i] = new SKPoint((float)sx, (float)sy);
                texs[j * (nx + 1) + i] = new SKPoint((float)(PlanetTerrain.Frac(lon / 360) * image.Width), (float)((90 - lat) / 180 * image.Height));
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
    private List<PlanetTileKey> VisibleTiles(int level)
    {
        var set = new HashSet<PlanetTileKey>();
        const double step = 48;
        for (var y = 0.0; y <= _view.Height + step; y += step)
        {
            for (var x = 0.0; x <= _view.Width + step; x += step)
            {
                if (_view.Unproject(Math.Min(x, _view.Width), Math.Min(y, _view.Height)) is not { } p)
                {
                    continue;
                }
                var (face, u, v) = PlanetMapTiles.FromVector(p, _view.Radius);
                set.Add(PlanetMapTiles.KeyAt(face, u, v, level, _view.Radius));
            }
        }
        return [.. set];
    }

    /// <summary>Dessine une tuile du cube, déformée par la projection sur une grille de 8 × 8 quadrilatères.</summary>
    private void DrawTile(SKCanvas canvas, SKPaint paint, SKImage image, PlanetTileKey key, SKRect sub)
    {
        const int n = 8;
        var r = _view.Radius;
        var size = 2 * r / (1 << key.Level);
        var u0 = -r + key.I * size;
        var v0 = -r + key.J * size;
        var positions = new SKPoint[(n + 1) * (n + 1)];
        var texs = new SKPoint[positions.Length];
        for (var j = 0; j <= n; j++)
        {
            for (var i = 0; i <= n; i++)
            {
                var p = CubeToSphere(key.Face, u0 + size * i / n, v0 + size * j / n, r);
                if (!_view.Project(p, out var sx, out var sy))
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
        using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        paint.Shader = shader;
        using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, positions, texs, null, indices);
        canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
        paint.Shader = null;
    }

    private static UnitVector CubeToSphere(int face, double u, double v, double radius)
    {
        var s = face % 2 == 0 ? radius : -radius;
        var a = face / 2;
        var x = a == 0 ? s : u;
        var y = a == 0 ? u : a == 1 ? s : v;
        var z = a == 2 ? s : v;
        var n = Math.Sqrt(x * x + y * y + z * z);
        return new UnitVector(x / n, y / n, z / n);
    }

    /// <summary>Amas : points de densité de loin ou quand ils sont trop nombreux, ronds de la couleur du minerai sinon.</summary>
    private void DrawMarks(SKCanvas canvas)
    {
        _drawnMarks.Clear();
        _drawnRocks.Clear();
        _detailedMarks.Clear();
        var marks = Marks;
        if (marks is null || marks.Count == 0)
        {
            return;
        }
        var w = _view.Width;
        var h = _view.Height;
        // de près, un amas dont le centre est hors de la vue peut encore y avoir des rochers
        var margin = IsDetailView ? Math.Max(CircleRadius, 20 / _view.MetersPerPixel) : CircleRadius;
        foreach (var mark in marks)
        {
            if (_view.Project(mark.Point, out var x, out var y) && x >= -margin && y >= -margin && x <= w + margin && y <= h + margin)
            {
                _drawnMarks.Add((x, y, mark));
            }
        }
        _circles = _view.IsAzimuthal && _drawnMarks.Count <= MaxCircles;
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        if (!_circles)
        {
            var r = _view.IsAzimuthal ? 2.2f : 1.6f;
            foreach (var (x, y, mark) in _drawnMarks)
            {
                paint.Color = new SKColor(mark.Color).WithAlpha(210);
                canvas.DrawCircle((float)x, (float)y, r, paint);
            }
            return;
        }
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = ToSk(Brush("Sx.BackgroundBrush")) };
        if (IsDetailView)
        {
            DrawRocks(canvas, paint, stroke);
        }
        foreach (var (x, y, mark) in _drawnMarks)
        {
            if (_detailedMarks.Contains(mark))
            {
                continue;
            }
            paint.Color = new SKColor(mark.Color);
            canvas.DrawCircle((float)x, (float)y, (float)CircleRadius, paint);
            canvas.DrawCircle((float)x, (float)y, (float)CircleRadius, stroke);
        }
    }

    private bool IsDetailView => _view.ViewWidthMeters <= DetailMaxWidth;

    /// <summary>Rochers un par un, en disques à la taille de leur modèle, dès que le plus gros de l'amas est assez grand à l'écran.</summary>
    private void DrawRocks(SKCanvas canvas, SKPaint paint, SKPaint stroke)
    {
        if (Rocks is not { } rocks)
        {
            return;
        }
        var applyRule = ApplyRule;
        foreach (var (_, _, mark) in _drawnMarks)
        {
            if (!rocks.TryGetValue(PlanetMapCellKey.Of(mark.Cluster), out var list))
            {
                continue;
            }
            var shown = list.Where(r => r.IsShown(applyRule)).ToList();
            if (shown.Count == 0 || shown.Max(r => r.Size) / _view.MetersPerPixel < MinRockPixels)
            {
                continue;
            }
            _detailedMarks.Add(mark);
            // les plus gros d'abord : un petit rocher posé contre un gros reste visible
            foreach (var rock in shown.OrderByDescending(r => r.Size))
            {
                if (!_view.Project(rock.Point, out var x, out var y))
                {
                    continue;
                }
                var radius = rock.Size / 2 / _view.MetersPerPixel;
                paint.Color = new SKColor(mark.Color).WithAlpha(215);
                canvas.DrawCircle((float)x, (float)y, (float)radius, paint);
                canvas.DrawCircle((float)x, (float)y, (float)radius, stroke);
                _drawnRocks.Add((x, y, radius, mark));
            }
        }
    }

    /// <summary>Le calcul de ces amas a échoué : leurs rochers seront redemandés la prochaine fois que l'image est refaite.</summary>
    public void ForgetRequestedRocks(IReadOnlyList<PlanetMapCluster> clusters)
    {
        foreach (var cluster in clusters)
        {
            _requestedRocks.Remove(PlanetMapCellKey.Of(cluster));
        }
    }

    /// <summary>Demande une seule fois les rochers des amas vus de près.</summary>
    private void RequestRocks()
    {
        if (!IsDetailView || !_circles || RocksRequested is null || Tiles is null)
        {
            return;
        }
        var missing = _drawnMarks.Select(m => m.Mark.Cluster).Where(c => _requestedRocks.Add(PlanetMapCellKey.Of(c))).ToList();
        if (missing.Count > 0)
        {
            Dispatcher.UIThread.Post(() => RocksRequested?.Invoke(this, missing), DispatcherPriority.Background);
        }
    }

    /// <summary>Côté d'un carreau du quadrillage, en mètres : 1, 2 ou 5 × une puissance de dix.</summary>
    internal static double GridStep(double metersPerPixel)
    {
        var min = MinGridPixels * metersPerPixel;
        var power = Math.Pow(10, Math.Floor(Math.Log10(min)));
        foreach (var k in new[] { 1, 2, 5 })
        {
            if (k * power >= min)
            {
                return k * power;
            }
        }
        return 10 * power;
    }

    /// <summary>Quadrillage nord-sud et est-ouest par-dessus le relief, sous 1 km de large : une ligne sur cinq est plus marquée.</summary>
    private void DrawGrid(SKCanvas canvas)
    {
        if (!IsDetailView)
        {
            return;
        }
        double ax = 0, ay = 0;
        if (_gridAnchor is not { } anchor || !_view.Project(anchor, out ax, out ay) || Math.Abs(ax) + Math.Abs(ay) > 20_000 / _view.MetersPerPixel)
        {
            _gridAnchor = PlanetMapView.ToVector(_view.CenterLatitude, _view.CenterLongitude);
            ax = _view.Width / 2;
            ay = _view.Height / 2;
        }
        var step = GridStep(_view.MetersPerPixel) / _view.MetersPerPixel;
        var color = ToSk(Brush("Sx.TextBrush"));
        using var minor = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = color.WithAlpha(28) };
        using var major = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = color.WithAlpha(70) };
        for (var i = (long)Math.Ceiling(-ax / step); ax + i * step <= _view.Width; i++)
        {
            var x = (float)(ax + i * step);
            canvas.DrawLine(x, 0, x, (float)_view.Height, i % 5 == 0 ? major : minor);
        }
        for (var i = (long)Math.Ceiling(-ay / step); ay + i * step <= _view.Height; i++)
        {
            var y = (float)(ay + i * step);
            canvas.DrawLine(0, y, (float)_view.Width, y, i % 5 == 0 ? major : minor);
        }
    }

    /// <summary>Nombre de rochers prévus dans les ronds, quand il y en a plus d'un.</summary>
    private void DrawMarkLabels(DrawingContext context)
    {
        if (!_circles || _drawnMarks.Count > MaxCircleLabels)
        {
            return;
        }
        var brush = Brush("Sx.OnAccentBrush");
        var typeface = Typeface(FontWeight.Bold);
        foreach (var (x, y, mark) in _drawnMarks)
        {
            if (mark.Rocks <= 1 || _detailedMarks.Contains(mark))
            {
                continue;
            }
            var ft = new FormattedText(mark.Rocks.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, brush);
            context.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
        }
    }

    private void DrawPlaces(DrawingContext context)
    {
        var places = Places;
        if (places is null)
        {
            return;
        }
        var fill = Brush("Sx.SurfaceBrush");
        var info = Brush("Sx.InfoBrush");
        var pen = new Pen(info, 1.5);
        var muted = Brush("Sx.SecondaryBrush");
        var hiddenPen = new Pen(muted, 1.3);
        var noSheetPen = new Pen(muted, 1.3, new DashStyle([2, 2], 0));
        var labels = _view.IsAzimuthal;
        foreach (var place in places)
        {
            if (!IsPlaceShown(place) || !ProjectPlace(place, out var x, out var y))
            {
                continue;
            }
            if (place.IsHub)
            {
                context.DrawEllipse(fill, pen, new Point(x, y), HubRadius, HubRadius);
                if (labels)
                {
                    DrawLabel(context, place.Name, x + HubRadius + 6, y);
                }
            }
            else
            {
                context.DrawRectangle(null, place.Kind.Length > 0 ? hiddenPen : noSheetPen, new Rect(x - 4, y - 4, 8, 8));
            }
        }
    }

    private bool ProjectPosition(double px, double py, double pz, out double x, out double y)
    {
        var r = Math.Sqrt(px * px + py * py + pz * pz);
        x = y = 0;
        return r > 1 && _view.Project(new UnitVector(px / r, py / r, pz / r), out x, out y);
    }

    /// <summary>Joueur (rond Info) et positions précédentes (trace).</summary>
    private void DrawTrailAndPlayer(DrawingContext context)
    {
        var info = Brush("Sx.InfoBrush");
        if (Trail is { Count: > 0 } trail)
        {
            var linePen = new Pen(info, 1.5);
            Point? prev = null;
            // le joueur peut avoir avancé depuis le dernier point du trajet
            foreach (var t in Player is { } last && !ReferenceEquals(last, trail[^1]) ? trail.Append(last) : trail)
            {
                if (!ProjectPosition(t.X, t.Y, t.Z, out var x, out var y))
                {
                    prev = null;
                    continue;
                }
                var pt = new Point(x, y);
                var isRead = t.Source == PlayerPositionSource.Screen;
                // points lus à l'écran, un tous les 100 m : de loin, inutile de tous les tracer
                if (isRead && prev is { } near && Math.Abs(near.X - x) + Math.Abs(near.Y - y) < 3)
                {
                    continue;
                }
                if (prev is { } q)
                {
                    using (context.PushOpacity(0.5))
                    {
                        context.DrawLine(linePen, q, pt);
                    }
                }
                if (!isRead)
                {
                    using (context.PushOpacity(0.6))
                    {
                        context.DrawEllipse(info, null, pt, 2.5, 2.5);
                    }
                }
                prev = pt;
            }
        }
        if (Player is { } player && ProjectPosition(player.X, player.Y, player.Z, out var px, out var py))
        {
            context.DrawEllipse(info, new Pen(Brush("Sx.TextBrush"), 2), new Point(px, py), 6, 6);
        }
    }

    /// <summary>Cible : anneau or ; trait pointillé depuis le joueur, avec la distance en ligne droite et le cap (comme le HUD).</summary>
    private void DrawTarget(DrawingContext context)
    {
        if (Target is not { } target || !ProjectPosition(target.X, target.Y, target.Z, out var tx, out var ty))
        {
            return;
        }
        var accent = Brush("Sx.AccentBrush");
        if (Player is { } player && ProjectPosition(player.X, player.Y, player.Z, out var px, out var py))
        {
            context.DrawLine(new Pen(accent, 2, new DashStyle([3, 3], 0)), new Point(px, py), new Point(tx, ty));
            var d = PlanetMapGeo.Distance(player.X, player.Y, player.Z, target.X, target.Y, target.Z);
            var cap = PlanetMapGeo.Heading(player.X, player.Y, player.Z, target.X, target.Y, target.Z);
            var text = $"{FormatKm(d)} · {Math.Round(cap) % 360:0}°";
            var ft = LabelText(text);
            var at = TargetLabelPosition(new Point(px, py), new Point(tx, ty), ft.Width, ft.Height);
            DrawLabel(context, text, at.X, at.Y);
        }
        context.DrawEllipse(null, new Pen(accent, 2.5), new Point(tx, ty), TargetRadius, TargetRadius);
    }

    /// <summary>
    /// Début de l'étiquette de distance (milieu de la hauteur) : au milieu du trait, ou à droite des deux cercles si elle en recouvrait un
    /// (joueur tout près de la cible : le rond du joueur masquait le premier chiffre).
    /// </summary>
    internal static Point TargetLabelPosition(Point player, Point target, double width, double height)
    {
        var middle = new Point((player.X + target.X) / 2 + 8, (player.Y + target.Y) / 2);
        var label = new Rect(middle.X - 4, middle.Y - height / 2 - 2, width + 8, height + 4).Inflate(TargetRadius + 2);
        return label.Contains(player) || label.Contains(target)
            ? new Point(Math.Max(player.X, target.X) + TargetRadius + 8, middle.Y)
            : middle;
    }

    /// <summary>Nom du lieu ou de l'amas survolé (hubs de loin, lieux cachés, amas).</summary>
    private void DrawHover(DrawingContext context)
    {
        if (_hoveredMark is { } mark)
        {
            foreach (var (x, y, m) in _drawnMarks)
            {
                if (ReferenceEquals(m, mark))
                {
                    var rocks = mark.Rocks > 1 ? $"{mark.Rocks} rochers prévus" : "1 rocher prévu";
                    DrawLabel(context, $"{MineralLabel?.Invoke(mark.Cluster.Mineral) ?? mark.Cluster.Mineral} · {rocks}", x + CircleRadius + 6, y);
                    return;
                }
            }
        }
        if (_hoveredPlace is { } place && ProjectPlace(place, out var px, out var py) && !(place.IsHub && _view.IsAzimuthal))
        {
            DrawLabel(context, place.Name, px + HubRadius + 6, py);
        }
    }

    /// <summary>Nom affiché d'un minerai à partir de sa clé (infobulle des amas).</summary>
    public Func<string, string>? MineralLabel { get; set; }

    internal static string FormatKm(double meters) =>
        meters >= 100_000 ? $"{(meters / 1000).ToString("N0", CultureInfo.CurrentCulture)} km"
        : meters >= 1000 ? $"{(meters / 1000).ToString("N2", CultureInfo.CurrentCulture)} km"
        : $"{meters.ToString("N0", CultureInfo.CurrentCulture)} m";

    private FormattedText LabelText(string text) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface(FontWeight.SemiBold), 12, Brush("Sx.TextBrush"));

    private void DrawLabel(DrawingContext context, string text, double x, double y)
    {
        var ft = LabelText(text);
        var rect = new Rect(x - 4, y - ft.Height / 2 - 2, ft.Width + 8, ft.Height + 4);
        context.DrawRectangle(Brush("Sx.OverlaySurfaceBrush"), null, rect);
        context.DrawText(ft, new Point(x, y - ft.Height / 2));
    }

    /// <summary>Légende en bas à droite : étendue de la vue, position et altitude sous la souris.</summary>
    private void DrawInfo(DrawingContext context)
    {
        string text;
        if (_view.MetersPerPixel >= _view.MaxMetersPerPixel * .999 && !_view.IsAzimuthal)
        {
            text = $"Planète entière · {FormatDistance(2 * Math.PI * _view.Radius)} de tour à l'équateur";
        }
        else
        {
            text = $"Vue {FormatDistance(_view.ViewWidthMeters)}";
            if (IsDetailView)
            {
                text += $" · carreaux de {GridStep(_view.MetersPerPixel).ToString("0.##", CultureInfo.CurrentCulture)} m";
            }
            if (_cursor is { } c && _view.Unproject(c.X, c.Y) is { } p)
            {
                var (lat, lon) = PlanetMapView.ToLatLon(p.X, p.Y, p.Z);
                text += $" · curseur {FormatAngle(lat)} / {FormatAngle(lon)}";
                if (Tiles?.Data.Terrain is { } terrain)
                {
                    text += $" · {Math.Round(terrain.Altitude(p)).ToString("N0", CultureInfo.CurrentCulture)} m";
                }
            }
        }
        var mono = Application.Current?.FindResource("Sx.FontMono") as FontFamily ?? FontFamily.Default;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(mono), 11, Brush("Sx.SecondaryBrush"));
        var x = Bounds.Width - 14 - ft.Width - 16;
        var y = Bounds.Height - 14 - ft.Height - 8;
        context.DrawRectangle(Brush("Sx.OverlaySurfaceBrush"), null, new Rect(x, y, ft.Width + 16, ft.Height + 8));
        context.DrawText(ft, new Point(x + 8, y + 4));
    }

    private static string FormatDistance(double meters) =>
        meters >= 10_000 ? $"{(meters / 1000).ToString("N0", CultureInfo.CurrentCulture)} km"
        : meters >= 1000 ? $"{(meters / 1000).ToString("N1", CultureInfo.CurrentCulture)} km"
        : $"{meters.ToString("N0", CultureInfo.CurrentCulture)} m";

    private static string FormatAngle(double deg) => deg.ToString("0.00", CultureInfo.CurrentCulture).Replace('-', '−') + "°";

    private Typeface Typeface(FontWeight weight)
    {
        var family = Application.Current?.FindResource("Sx.FontSans") as FontFamily ?? FontFamily.Default;
        return new Typeface(family, FontStyle.Normal, weight);
    }

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    private static SKColor ToSk(IBrush brush) =>
        brush is ISolidColorBrush s ? new SKColor(s.Color.R, s.Color.G, s.Color.B, s.Color.A) : SKColors.Black;

    /// <summary>Tout ce dont dépend l'image. Les listes sont remplacées, jamais modifiées sur place : comparer les références suffit.</summary>
    private readonly record struct ImageState(PixelSize Size, double Scale, double Width, double Height, double Radius, double Latitude, double Longitude, double MetersPerPixel,
        PlanetMapTiles? Tiles, IReadOnlyList<PlanetMapMark>? Marks, IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>? Rocks, bool ApplyRule,
        SKColor Background, SKColor Text);
}
