using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Data;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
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
        ILogger<PlanetMapTabViewModel> logger)
    {
        _dataService = dataService;
        _store = store;
        _positionService = position;
        _overlay = overlay;
        _logger = logger;
        Session = new PlanetMapSession(store, signatures, logger);
        Compute = new PlanetMapComputeViewModel(compute, dataService, Session);
        Filters = new PlanetMapFiltersViewModel();
        Layers = new PlanetMapLayersViewModel(Session, Filters, Compute, store, logger);
        Terrain = new PlanetMapTerrainViewModel();
        Selection = new PlanetMapSelectionViewModel(Session, Filters, position, targetService);
        Position = new PlanetMapPositionViewModel(position, screenPosition, ntp);
        Search = new PlanetMapSearchViewModel(Session);
        Rocks = new PlanetMapRocksViewModel(logger);

        Compute.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsEmptyHintVisible));
        Layers.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(nameof(IsEmptyHintVisible));
            // « Couches » et « Terrain » s'ouvrent au même endroit
            if (e.PropertyName == nameof(PlanetMapLayersViewModel.IsOpen) && Layers.IsOpen)
            {
                Terrain.IsOpen = false;
            }
        };
        Terrain.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlanetMapTerrainViewModel.IsOpen) && Terrain.IsOpen)
            {
                Layers.IsOpen = false;
            }
            else if (e.PropertyName == nameof(PlanetMapTerrainViewModel.Style))
            {
                OnPropertyChanged(nameof(IsEmptyHintVisible));
            }
        };
        Position.Moved += (_, _) => Selection.Update();
        Search.PlaceChosen += (_, place) => ShowPlace(place);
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

    /// <summary>Onglet « Amas » : fiche et cible.</summary>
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
        Terrain.SetLegend(value?.TerrainLegend);
    }

    /// <summary>Demande de centrage de la carte (« Centrer sur moi », capture du CLI…).</summary>
    [ObservableProperty]
    private PlanetMapCenterRequest? _centerRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyHintVisible))]
    private bool _isLoadingData;

    /// <summary>Ni minerai ni terrain affiché, et pas de panneau de calcul : « Aucun minerai affiché ».</summary>
    public bool IsEmptyHintVisible => Compute.Panel == PlanetComputePanel.None && !IsLoadingData && Layers.HasNothingChecked && Terrain.Style.IsEmpty;

    /// <summary>Onglet du panneau de droite : vrai pour « Amas », faux pour « Filtres ».</summary>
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

    /// <summary>Clic sur la carte : amas ou lieu sous la souris, ou null.</summary>
    public void OnMapItemClicked(object? item)
    {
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

    protected override Task OnFirstShowAsync() => Dispatcher.UIThread.InvokeAsync(() =>
    {
        Position.Start();
        return LoadAsync(reload: false);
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
        Filters.SetModels(Session.Summary.Models);
        Layers.Update();
    }

    private async Task RefreshSummaryAsync()
    {
        await Session.RefreshSummaryAsync();
        Compute.Update();
    }
}
