using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;
using StarXelem.Components.PlanetMap;
using StarXelem.Extensions;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;

namespace StarXelem.Components;

/// <summary>
/// Carte d'une planète (maquette A v2, Documents/2026-12-21-maquettes-carte-nyx1.html) : fond tiré du p4k, lieux, zoom à la molette et déplacement
/// à la souris. Le fond et les amas sont dessinés par SkiaSharp dans une image
/// (<see cref="PlanetMapBackground"/>, <see cref="PlanetMapGrid"/>, <see cref="PlanetMapMarkLayer"/>) ; les lieux et la légende le sont par Avalonia, avec la police de la
/// charte (<see cref="PlanetMapOverlayLayer"/>). La souris est traitée dans <c>PlanetMapControl.Pointer.cs</c>.
/// </summary>
public sealed partial class PlanetMapControl : Control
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

    public static readonly StyledProperty<PlanetTerrainStyle> TerrainProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetTerrainStyle>(nameof(Terrain), PlanetTerrainStyle.Empty);

    public static readonly StyledProperty<IReadOnlyList<PlanetUserPoint>?> PointsProperty =
        AvaloniaProperty.Register<PlanetMapControl, IReadOnlyList<PlanetUserPoint>?>(nameof(Points));

    public static readonly StyledProperty<PlanetMapTarget?> SelectedProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetMapTarget?>(nameof(Selected));

    public static readonly StyledProperty<PlanetUserPoint?> DraftProperty =
        AvaloniaProperty.Register<PlanetMapControl, PlanetUserPoint?>(nameof(Draft));

    public static readonly StyledProperty<bool> IsPickingProperty =
        AvaloniaProperty.Register<PlanetMapControl, bool>(nameof(IsPicking));

    private readonly PlanetMapGrid _grid = new();
    private readonly PlanetMapMarkLayer _markLayer = new();
    private readonly PlanetMapOverlayLayer _overlayLayer;

    private PlanetMapView _view = new(1_000_000);

    /// <summary>Fond, quadrillage et amas, gardés d'un rendu à l'autre : le survol ne redessine que les textes, les lieux et la cible.</summary>
    private WriteableBitmap? _bitmap;

    /// <summary>État dont <see cref="_bitmap"/> a été tirée ; null quand une tuile vient d'arriver, pour la refaire.</summary>
    private ImageState? _imageState;

    /// <summary>Vue « planète entière » tant que l'utilisateur n'a ni zoomé ni déplacé la carte : elle suit la taille du contrôle.</summary>
    private bool _followWholePlanet = true;
    private bool _redrawPosted;
    private int _lastVisibleCount = -1;
    private double _lastScale;

    /// <summary>Amas déjà demandés par <see cref="RocksRequested"/>.</summary>
    private readonly HashSet<PlanetMapCellKey> _requestedRocks = [];

    static PlanetMapControl()
    {
        AffectsRender<PlanetMapControl>(TilesProperty, PlacesProperty, MarksProperty, ShowHubsProperty, ShowHiddenPlacesProperty, ShowNoSheetPlacesProperty,
            TargetProperty, PlayerProperty, TrailProperty, RocksProperty, ApplyRuleProperty, TerrainProperty, PointsProperty, SelectedProperty, DraftProperty);
        FocusableProperty.OverrideDefaultValue<PlanetMapControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<PlanetMapControl>(true);
    }

    public PlanetMapControl()
    {
        _overlayLayer = new PlanetMapOverlayLayer(this);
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

    /// <summary>Calque « Terrain » : zones et étiquettes de biome affichées.</summary>
    public PlanetTerrainStyle Terrain
    {
        get => GetValue(TerrainProperty);
        set => SetValue(TerrainProperty, value);
    }

    /// <summary>Points de l'utilisateur à dessiner.</summary>
    public IReadOnlyList<PlanetUserPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    /// <summary>Amas, lieu ou point dont la fiche est ouverte : anneau blanc (l'anneau or est celui de la cible).</summary>
    public PlanetMapTarget? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Point en cours de saisie, dessiné en pointillé.</summary>
    public PlanetUserPoint? Draft
    {
        get => GetValue(DraftProperty);
        set => SetValue(DraftProperty, value);
    }

    /// <summary>Un clic choisit un endroit (<see cref="PlaceClicked"/>) au lieu d'un amas ou d'un lieu.</summary>
    public bool IsPicking
    {
        get => GetValue(IsPickingProperty);
        set => SetValue(IsPickingProperty, value);
    }

    /// <summary>Nom affiché d'un minerai à partir de sa clé (infobulle des amas).</summary>
    public Func<string, string>? MineralLabel { get; set; }

    /// <summary>Amas de la vue dont il faut calculer les rochers (vue de moins de <see cref="PlanetMapGrid.MaxWidth"/> m de large).</summary>
    public event EventHandler<IReadOnlyList<PlanetMapCluster>>? RocksRequested;

    /// <summary>
    /// Clic sans déplacement : le point (<see cref="PlanetUserPoint"/>), l'amas (<see cref="PlanetMapMark"/>) ou le lieu (<see cref="PlanetMapPlace"/>) sous la
    /// souris, ou null.
    /// </summary>
    public event EventHandler<object?>? ItemClicked;

    /// <summary>Clic pendant <see cref="IsPicking"/> : direction du point visé, et taille d'un pixel en mètres.</summary>
    public event EventHandler<(UnitVector Direction, double MetersPerPixel)>? PlaceClicked;

    /// <summary>Taille d'un pixel en mètres, après chaque image où elle change.</summary>
    public event EventHandler<double>? ScaleChanged;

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
        else if (change.Property == IsPickingProperty)
        {
            Cursor = DefaultCursor;
            if (IsPicking)
            {
                // le clavier suit la carte : Échap abandonne le placement
                Focus();
            }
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
        var state = new ImageState(size, scale, w, h, _view.Radius, _view.CenterLatitude, _view.CenterLongitude, _view.MetersPerPixel, Tiles, Terrain, Marks, Rocks, ApplyRule,
            ToSk(this.FindBrush("Sx.BackgroundBrush")), ToSk(this.FindBrush("Sx.TextBrush")));
        if (_bitmap is null || state != _imageState)
        {
            RedrawBitmap(state);
            _imageState = state;
            RequestRocks();
            ReportVisibleCount();
            ReportScale();
        }
        // rectangle source en pixels : sans lui, une capture (RenderTargetBitmap à 96 ppp) collait l'image pixel pour pixel, agrandie de l'échelle de l'écran
        context.DrawImage(_bitmap, new Rect(0, 0, size.Width, size.Height), new Rect(0, 0, w, h));
        _markLayer.DrawLabels(context, this.FindBrush("Sx.OnAccentBrush"), PlanetMapOverlayLayer.Typeface(FontWeight.Bold));
        _overlayLayer.DrawPlaces(context);
        _overlayLayer.DrawPoints(context);
        _overlayLayer.DrawSelected(context, _markLayer);
        _overlayLayer.DrawTrailAndPlayer(context);
        _overlayLayer.DrawTarget(context, _markLayer);
        DrawHover(context);
        _overlayLayer.DrawInfo(context, _cursor);
        _overlayLayer.DrawTerrainInfo(context, _cursor);
    }

    /// <summary>Refait l'image : fond, quadrillage et amas. Coûte jusqu'à 0,6 s quand tous les minerais sont affichés sur la planète entière.</summary>
    [MemberNotNull(nameof(_bitmap))]
    private void RedrawBitmap(ImageState state)
    {
        var size = state.Size;
        if (_bitmap is null || _bitmap.PixelSize != size)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var fb = _bitmap.Lock();
        var info = new SKImageInfo(fb.Size.Width, fb.Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info, fb.Address, fb.RowBytes);
        var canvas = surface.Canvas;
        canvas.Clear(state.Background);
        canvas.Scale((float)state.Scale);
        if (state.Tiles is { } tiles)
        {
            PlanetMapBackground.Draw(canvas, _view, tiles);
            // « rien » est dessiné aussi, une fois le calque créé : c'est ce qui libère ses tuiles
            if (!state.Terrain.IsEmpty || tiles.HasTerrainOverlay)
            {
                PlanetMapBackground.DrawTerrain(canvas, _view, tiles.TerrainOverlay, state.Terrain);
            }
        }
        _grid.Draw(canvas, _view, state.Text);
        _markLayer.Draw(canvas, _view, state.Marks, state.Rocks, state.ApplyRule, state.Background);
    }

    /// <summary>Nom de l'amas ou du lieu survolé.</summary>
    private void DrawHover(DrawingContext context)
    {
        if (_hoveredMark is { } mark && _markLayer.PositionOf(mark) is { } at)
        {
            _overlayLayer.DrawHoveredMark(context, mark, at);
        }
        else if (_hoveredPlace is { } place)
        {
            _overlayLayer.DrawHoveredPlace(context, place);
        }
    }

    private void ReportVisibleCount()
    {
        var visible = _markLayer.CountVisible(_view);
        if (visible != _lastVisibleCount)
        {
            // après le dessin : un changement de liaison pendant le rendu est refusé par Avalonia
            _lastVisibleCount = visible;
            Dispatcher.UIThread.Post(() => VisibleCountChanged?.Invoke(this, visible), DispatcherPriority.Background);
        }
    }

    private void ReportScale()
    {
        var scale = _view.MetersPerPixel;
        if (!scale.Equals(_lastScale))
        {
            _lastScale = scale;
            Dispatcher.UIThread.Post(() => ScaleChanged?.Invoke(this, scale), DispatcherPriority.Background);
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
        if (!PlanetMapGrid.IsVisible(_view) || !_markLayer.AreCircles || RocksRequested is null || Tiles is null)
        {
            return;
        }
        var missing = _markLayer.Clusters.Where(c => _requestedRocks.Add(PlanetMapCellKey.Of(c))).ToList();
        if (missing.Count > 0)
        {
            Dispatcher.UIThread.Post(() => RocksRequested?.Invoke(this, missing), DispatcherPriority.Background);
        }
    }

    private static SKColor ToSk(IBrush brush) =>
        brush is ISolidColorBrush s ? new SKColor(s.Color.R, s.Color.G, s.Color.B, s.Color.A) : SKColors.Black;

    /// <summary>Tout ce dont dépend l'image. Les listes sont remplacées, jamais modifiées sur place : comparer les références suffit.</summary>
    private readonly record struct ImageState(PixelSize Size, double Scale, double Width, double Height, double Radius, double Latitude, double Longitude, double MetersPerPixel,
        PlanetMapTiles? Tiles, PlanetTerrainStyle Terrain, IReadOnlyList<PlanetMapMark>? Marks, IReadOnlyDictionary<PlanetMapCellKey, IReadOnlyList<PlanetMapRock>>? Rocks, bool ApplyRule,
        SKColor Background, SKColor Text);
}
