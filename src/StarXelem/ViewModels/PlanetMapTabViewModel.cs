using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Data;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;

namespace StarXelem.ViewModels;

/// <summary>
/// Écran « Carte de Nyx I » (maquette A v2, Documents/2026-12-21-maquettes-carte-nyx1.html) : lit les données de la planète et relie les blocs de l'écran,
/// qui ont chacun leur ViewModel et leur vue.
/// </summary>
public partial class PlanetMapTabViewModel : PageViewModelBase
{
    /// <summary>Largeur de la vue centrée sur un lieu cherché, en mètres.</summary>
    private const double SearchedPlaceWidth = 20_000;

    private readonly IPlanetMapDataService _dataService;
    private readonly IPlanetMapStore _store;
    private readonly IPlayerPositionService _positionService;
    private readonly IPlanetOverlayService _overlay;
    private readonly ILogger<PlanetMapTabViewModel> _logger;
    private CancellationTokenSource? _loadCts;

    public PlanetMapTabViewModel(IPlanetMapDataService dataService, IPlanetMapStore store, IPlanetRockComputeService compute, IPlayerPositionService position,
        IScreenPositionService screenPosition, INetworkTimeService ntp, IMineralSignatureRepository signatures, IPlanetTargetService targetService, IPlanetOverlayService overlay,
        IPlanetUserPointStore points, ICurrentServerService server, ILogger<PlanetMapTabViewModel> logger)
    {
        _dataService = dataService;
        _store = store;
        _positionService = position;
        _overlay = overlay;
        _logger = logger;
        Session = new PlanetMapSession(store, signatures, logger);
        Compute = new PlanetMapComputeViewModel(compute, dataService, Session);
        Filters = new PlanetMapFiltersViewModel();
        Points = new PlanetMapPointsViewModel(points, server, Session, position, ntp, logger);
        Layers = new PlanetMapLayersViewModel(Session, Filters, Compute, Points, store, logger);
        Terrain = new PlanetMapTerrainViewModel();
        Rocks = new PlanetMapRocksViewModel(logger);
        Selection = new PlanetMapSelectionViewModel(Session, Filters, Points, Rocks, position, targetService);
        Position = new PlanetMapPositionViewModel(position, screenPosition, ntp);
        Search = new PlanetMapSearchViewModel(Session);

        Compute.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsEmptyHintVisible));
        Layers.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(nameof(IsEmptyHintVisible));
            // « Ajouter un point », « Couches » et « Terrain » s'ouvrent au même endroit
            if (e.PropertyName == nameof(PlanetMapLayersViewModel.IsOpen) && Layers.IsOpen)
            {
                Terrain.IsOpen = false;
                Points.IsAddOpen = false;
            }
        };
        Terrain.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlanetMapTerrainViewModel.IsOpen) && Terrain.IsOpen)
            {
                Layers.IsOpen = false;
                Points.IsAddOpen = false;
            }
            else if (e.PropertyName == nameof(PlanetMapTerrainViewModel.Style))
            {
                OnPropertyChanged(nameof(IsEmptyHintVisible));
            }
        };
        Selection.CenterRequested += (_, item) =>
        {
            var (lat, lon) = PlanetMapView.ToLatLon(item.X, item.Y, item.Z);
            CenterRequest = new PlanetMapCenterRequest(lat, lon, 0);
        };
        Points.PropertyChanged += (_, e) => OnPointsChanged(e.PropertyName);
        Points.PointChosen += (_, point) => ShowPoint(point);
        Points.PointSaved += (_, point) => Selection.OnPointSaved(point);
        Points.PointDeleted += (_, point) => Selection.OnPointDeleted(point);
        server.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            Points.UpdateServer();
            Selection.Update();
        });
        Position.Moved += (_, _) =>
        {
            Points.OnPlayerMoved();
            Selection.Update();
        };
        Position.PropertyChanged += (_, e) =>
        {
            // le bandeau change à chaque seconde d'âge de la position
            if (e.PropertyName == nameof(PlanetMapPositionViewModel.PositionBanner))
            {
                Points.UpdatePosition();
            }
        };
        Search.ItemChosen += (_, item) =>
        {
            switch (item)
            {
                case PlanetMapPlace place:
                    ShowPlace(place);
                    break;
                case PlanetPointItem { Point: var point }:
                    ShowPoint(point);
                    break;
            }
        };
        _overlay.IsOpenChanged += (_, _) => IsOverlayOpen = _overlay.IsOpen;
        compute.MineralSaved += (_, key) => Dispatcher.UIThread.Post(async () =>
        {
            await RefreshSummaryAsync();
            Layers.InvalidateClusters(key);
        });
        _dataService.CurrentVersionChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (IsLoaded)
            {
                _ = LoadAsync(reload: true);
            }
        });
    }

    public override string Name => "Carte de Nyx I";

    public override IVisualSourceViewModel Icon => new FluentIconVisualViewModel(FluentIcons.Common.Symbol.Map);

    protected override string NavIconData => "M3 6l6-2 6 2 6-2v14l-6 2-6-2-6 2zM9 4v14M15 6v14";

    /// <summary>Données communes aux blocs : lieux, rayon, minerais.</summary>
    public PlanetMapSession Session { get; }

    /// <summary>Panneau de calcul des rochers.</summary>
    public PlanetMapComputeViewModel Compute { get; }

    /// <summary>Menu « Couches » et amas dessinés.</summary>
    public PlanetMapLayersViewModel Layers { get; }

    /// <summary>Panneau « Terrain » : zones et étiquettes de biome.</summary>
    public PlanetMapTerrainViewModel Terrain { get; }

    /// <summary>Onglet « Filtres ».</summary>
    public PlanetMapFiltersViewModel Filters { get; }

    /// <summary>Points de l'utilisateur.</summary>
    public PlanetMapPointsViewModel Points { get; }

    /// <summary>Onglet « Fiche » : amas, lieu ou point choisi, et cible.</summary>
    public PlanetMapSelectionViewModel Selection { get; }

    /// <summary>Position du joueur.</summary>
    public PlanetMapPositionViewModel Position { get; }

    /// <summary>Recherche d'un lieu.</summary>
    public PlanetMapSearchViewModel Search { get; }

    /// <summary>Rochers un par un, de près.</summary>
    public PlanetMapRocksViewModel Rocks { get; }

    /// <summary>Fond de carte du p4k chargé.</summary>
    [ObservableProperty]
    private PlanetMapTiles? _tiles;

    partial void OnTilesChanged(PlanetMapTiles? value)
    {
        Rocks.SetData(value?.Data);
        // les SCU de la fiche dépendent de ces données
        Selection.Update();
        Terrain.SetLegend(value?.TerrainLegend);
        Points.CanAddOnMap = value is not null;
    }

    /// <summary>Demande de centrage de la carte (« Centrer sur moi », capture du CLI…).</summary>
    [ObservableProperty]
    private PlanetMapCenterRequest? _centerRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyHintVisible))]
    private bool _isLoadingData;

    /// <summary>Ni minerai, ni terrain, ni point affiché, et pas de panneau de calcul : « Aucun minerai affiché ».</summary>
    public bool IsEmptyHintVisible => Compute.Panel == PlanetComputePanel.None && !IsLoadingData && Layers.HasNothingChecked && Terrain.Style.IsEmpty
                                      && !Points.IsShown && !Points.IsPickingPosition;

    /// <summary>Onglet du panneau de droite : vrai pour « Fiche », faux pour « Filtres ».</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltersTab))]
    private bool _isClusterTab;

    public bool IsFiltersTab => !IsClusterTab;

    /// <summary>L'overlay de guidage est affiché par-dessus le jeu.</summary>
    [ObservableProperty]
    private bool _isOverlayOpen;

    /// <summary>Données lues et fond de la planète entière prêt (capture d'écran du CLI).</summary>
    public bool IsReadyForScreenshot => !IsLoadingData
                                        && (_dataService.CurrentVersion is not { } v || Tiles is { GlobalImage: not null } t && t.Data.GameVersion == v);

    [RelayCommand]
    private void ShowFiltersTab() => IsClusterTab = false;

    [RelayCommand]
    private void ShowClusterTab() => IsClusterTab = true;

    [RelayCommand]
    private void ToggleOverlay() => _overlay.Toggle();

    [RelayCommand]
    private void CenterOnMe()
    {
        if (Position.Player is { } p)
        {
            CenterRequest = new PlanetMapCenterRequest(p.Latitude, p.Longitude, 0);
        }
    }

    private void OnPointsChanged(string? property)
    {
        switch (property)
        {
            case nameof(PlanetMapPointsViewModel.IsAddOpen) when Points.IsAddOpen:
                Layers.IsOpen = false;
                Terrain.IsOpen = false;
                break;
            case nameof(PlanetMapPointsViewModel.IsEditing) when Points.IsEditing:
                // la saisie remplace la fiche
                IsClusterTab = true;
                break;
            case nameof(PlanetMapPointsViewModel.IsShown) or nameof(PlanetMapPointsViewModel.IsPickingPosition):
                OnPropertyChanged(nameof(IsEmptyHintVisible));
                break;
        }
    }

    /// <summary>Clic sur la carte pendant le placement d'un point : il est posé sur le sol, d'après le relief.</summary>
    public void OnMapPlaceClicked(UnitVector direction, double metersPerPixel)
    {
        if (Tiles?.Data.Terrain is { } terrain)
        {
            var (face, u, v) = direction.ToCube(terrain.Radius);
            Points.PlaceOnMap(direction, terrain.AltitudeWithRelief(face, u, v), metersPerPixel);
        }
    }

    /// <summary>Clic sur la carte : amas, lieu ou point sous la souris, ou null.</summary>
    public void OnMapItemClicked(object? item)
    {
        if (Points.IsEditing)
        {
            return;
        }
        switch (item)
        {
            case PlanetMapMark mark:
                Selection.Select(mark.Cluster, null);
                IsClusterTab = true;
                break;
            case PlanetMapPlace place:
                Selection.Select(null, place);
                IsClusterTab = true;
                break;
            case PlanetUserPoint point:
                Selection.Select(null, null, point);
                IsClusterTab = true;
                break;
            default:
                Selection.Update();
                break;
        }
    }

    /// <summary>« Voir sur la carte » de l'écran Minage : ce minerai seul, sur la planète entière ; les filtres sont gardés.</summary>
    public void ShowMineral(string key)
    {
        Layers.CheckOnly(key);
        CenterRequest = PlanetMapCenterRequest.WholePlanet();
    }

    /// <summary>Lieu choisi dans la recherche : la carte se centre dessus et sa fiche s'ouvre.</summary>
    private void ShowPlace(PlanetMapPlace place)
    {
        var (lat, lon) = PlanetMapView.ToLatLon(place.X, place.Y, place.Z);
        CenterRequest = new PlanetMapCenterRequest(lat, lon, SearchedPlaceWidth);
        Layers.ShowPlaceLayer(place);
        OnMapItemClicked(place);
    }

    /// <summary>Point choisi dans la liste ou la recherche, ou collé : la carte se centre dessus et sa fiche s'ouvre.</summary>
    private void ShowPoint(PlanetUserPoint point)
    {
        var (lat, lon) = PlanetMapView.ToLatLon(point.X, point.Y, point.Z);
        CenterRequest = new PlanetMapCenterRequest(lat, lon, 0);
        Points.IsShown = true;
        OnMapItemClicked(point);
    }

    protected override Task OnFirstShowAsync() => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        Position.Start();
        await Points.LoadAsync();
        await LoadAsync(reload: false);
    });

    /// <summary>Lit la base de la carte, puis les données du p4k s'il est chargé (fond, lieux à jour, liste des minerais).</summary>
    private async Task LoadAsync(bool reload)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        await Session.LoadMineralNamesAsync(cts.Token);
        await RefreshSummaryAsync();
        if (!reload)
        {
            ApplySummaryContext();
        }

        var old = Tiles;
        if (old is not null && old.Data.GameVersion != _dataService.CurrentVersion)
        {
            Tiles = null;
            old.Dispose();
        }
        if (_dataService.CurrentVersion is null)
        {
            Compute.Update();
            return;
        }
        IsLoadingData = true;
        Compute.Update();
        try
        {
            var data = await _dataService.GetAsync(cts.Token);
            if (data is null || cts.IsCancellationRequested)
            {
                return;
            }
            var minerals = await Task.Run(() => PlanetMineral.FromDraws(PlanetDistributionThresholds.Compute(data.Terrain.Data, data.Catalog), data.Catalog), cts.Token);
            Session.MineralKeys = minerals.Select(m => m.Key).ToList();
            Session.Radius = data.Terrain.Radius;
            Session.Places = data.MapPlaces();
            _positionService.Frame = data.Frame;
            if (Tiles?.Data != data)
            {
                Tiles?.Dispose();
                Tiles = new PlanetMapTiles(data, PlanetMapTiles.DefaultCacheRoot, _logger);
            }
            UpdateContext();
            if (Session.Summary.ContextVersion?.Key != data.GameVersion.Key)
            {
                // signatures lues en tâche de fond : le contexte est enregistré quand elles sont prêtes
                var summary = Session.Summary;
                var context = await Task.Run(() => data.ContextAsync(new PlanetRockPlacement(data.Terrain, data.Catalog), minerals, summary), cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                await _store.SaveContextAsync(context, cts.Token);
                await RefreshSummaryAsync();
                Session.Places = Session.Summary.Places;
                UpdateContext();
                Selection.Update();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture des données de Nyx I impossible");
        }
        finally
        {
            if (_loadCts == cts)
            {
                IsLoadingData = false;
            }
            Compute.Update();
        }
    }

    /// <summary>Lieux, rayon et repère enregistrés : la carte s'affiche avant la lecture du p4k.</summary>
    private void ApplySummaryContext()
    {
        if (Session.Summary.Radius > 0)
        {
            Session.Radius = Session.Summary.Radius;
        }
        Session.Places = Session.Summary.Places;
        UpdateContext();
        if (_positionService.Frame is null && Session.Summary.Frame is { } frame)
        {
            _positionService.Frame = frame;
        }
    }

    /// <summary>Met les filtres et les couches à jour d'après la base de la carte.</summary>
    private void UpdateContext()
    {
        Filters.SetGemMinerals(Session.MineralKeys.Concat(Session.Summary.Minerals.Select(m => m.Key)).Where(Session.IsGem));
        Layers.Update();
    }

    private async Task RefreshSummaryAsync()
    {
        await Session.RefreshSummaryAsync();
        Compute.Update();
    }
}
