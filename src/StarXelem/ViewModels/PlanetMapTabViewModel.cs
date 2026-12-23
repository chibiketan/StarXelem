using System.Globalization;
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

/// <summary>État du panneau de calcul des rochers (maquette, section 6).</summary>
public enum PlanetComputePanel
{
    /// <summary>Tout est calculé pour la version chargée : pas de panneau.</summary>
    None,

    /// <summary>A : jamais calculé.</summary>
    ToCompute,

    /// <summary>B : calcul en cours, barre compacte en bas de la carte.</summary>
    Running,

    /// <summary>C : arrêté, une partie des minerais est finie.</summary>
    Stopped,

    /// <summary>D : les amas viennent d'une autre version du jeu.</summary>
    NewVersion,

    /// <summary>E : échec sur un minerai.</summary>
    Failed,

    /// <summary>F : aucun Data.p4k chargé.</summary>
    NoP4k,
}

/// <summary>
/// Écran « Carte de Nyx I » (maquette A v2, Documents/2026-12-21-maquettes-carte-nyx1.html) : fond de carte, zoom, hubs et calcul des rochers
/// lancé depuis la carte (sous-étape 6a) ; couches, filtres, fiche des amas, cible et position du joueur (sous-étape 6b, fichiers partiels).
/// </summary>
public partial class PlanetMapTabViewModel : PageViewModelBase
{
    private readonly IPlanetMapDataService _dataService;
    private readonly IPlanetMapStore _store;
    private readonly IPlanetRockComputeService _compute;
    private readonly IPlayerPositionService _position;
    private readonly IScreenPositionService _screenPosition;
    private readonly INetworkTimeService _ntp;
    private readonly IMineralSignatureRepository _signatures;
    private readonly IPlanetTargetService _targetService;
    private readonly IPlanetOverlayService _overlay;
    private readonly ILogger<PlanetMapTabViewModel> _logger;
    private PlanetMapSummary _summary = PlanetMapSummary.Empty;
    private IReadOnlyList<string> _mineralKeys = [];
    private Dictionary<string, string> _mineralNames = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _loadCts;

    public PlanetMapTabViewModel(IPlanetMapDataService dataService, IPlanetMapStore store, IPlanetRockComputeService compute, IPlayerPositionService position,
        IScreenPositionService screenPosition, INetworkTimeService ntp, IMineralSignatureRepository signatures, IPlanetTargetService targetService, IPlanetOverlayService overlay,
        ILogger<PlanetMapTabViewModel> logger)
    {
        _dataService = dataService;
        _store = store;
        _compute = compute;
        _position = position;
        _screenPosition = screenPosition;
        _ntp = ntp;
        _signatures = signatures;
        _targetService = targetService;
        _overlay = overlay;
        _overlay.IsOpenChanged += (_, _) => IsOverlayOpen = _overlay.IsOpen;
        _logger = logger;
        InitFilters();
        _compute.StateChanged += (_, _) => Dispatcher.UIThread.Post(UpdatePanel);
        _compute.MineralSaved += (_, key) => Dispatcher.UIThread.Post(async () =>
        {
            await RefreshSummaryAsync();
            InvalidateClusters(key);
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

    /// <summary>Fond de carte du p4k chargé.</summary>
    [ObservableProperty]
    private PlanetMapTiles? _tiles;

    /// <summary>Demande de centrage de la carte (« Centrer sur moi », capture du CLI…).</summary>
    [ObservableProperty]
    private PlanetMapCenterRequest? _centerRequest;

    /// <summary>Lieux de la planète (les hubs sont affichés).</summary>
    [ObservableProperty]
    private IReadOnlyList<PlanetMapPlace> _places = [];

    /// <summary>Rayon de la planète, en mètres.</summary>
    [ObservableProperty]
    private double _radius = 1_000_000;

    [ObservableProperty]
    private bool _isLoadingData;

    partial void OnIsLoadingDataChanged(bool value) => UpdateEmptyHint();

    [ObservableProperty]
    private string _clusterCount = "0 amas affiché";

    // ------------------------------------------------------------------ panneau de calcul

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCenterPanel), nameof(IsRunning), nameof(IsToneWarning), nameof(IsToneDanger), nameof(IsToneNeutral))]
    private PlanetComputePanel _panel = PlanetComputePanel.None;

    /// <summary>Panneau au centre de la carte (tous les états sauf le calcul en cours).</summary>
    public bool HasCenterPanel => Panel is not (PlanetComputePanel.None or PlanetComputePanel.Running);

    public bool IsRunning => Panel == PlanetComputePanel.Running;

    /// <summary>Tons de la pastille du panneau (accent par défaut).</summary>
    public bool IsToneWarning => Panel is PlanetComputePanel.Stopped or PlanetComputePanel.NewVersion;

    public bool IsToneDanger => Panel == PlanetComputePanel.Failed;

    public bool IsToneNeutral => Panel == PlanetComputePanel.NoP4k;

    [ObservableProperty]
    private string _panelTitle = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPanelBadge))]
    private string _panelBadge = "";

    /// <summary>Badge rouge (échec) plutôt qu'orange.</summary>
    [ObservableProperty]
    private bool _isBadgeDanger;

    public bool HasPanelBadge => PanelBadge.Length > 0;

    [ObservableProperty]
    private string _panelText = "";

    [ObservableProperty]
    private string _primaryLabel = "";

    [ObservableProperty]
    private bool _canStart;

    [ObservableProperty]
    private bool _canSkip;

    [ObservableProperty]
    private string _progressTitle = "";

    [ObservableProperty]
    private string _progressTime = "";

    [ObservableProperty]
    private string _progressDetail = "";

    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private bool _isStopping;

    /// <summary>Pied du menu Couches : date et version du calcul des rochers.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasComputedFooter))]
    private string _computedFooter = "";

    public bool HasComputedFooter => ComputedFooter.Length > 0;

    [ObservableProperty]
    private bool _isLayersOpen;

    /// <summary>Données lues et fond de la planète entière prêt (capture d'écran du CLI).</summary>
    public bool IsReadyForScreenshot => !IsLoadingData
                                        && (_dataService.CurrentVersion is not { } v || Tiles is { GlobalImage: not null } t && t.Data.GameVersion == v);

    protected override Task OnFirstShowAsync() => Dispatcher.UIThread.InvokeAsync(() =>
    {
        InitPosition();
        return LoadAsync(reload: false);
    });

    /// <summary>Lit la base de la carte, puis les données du p4k s'il est chargé (fond, lieux à jour, liste des minerais).</summary>
    private async Task LoadAsync(bool reload)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        await LoadMineralNamesAsync(cts.Token);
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
            UpdatePanel();
            return;
        }
        IsLoadingData = true;
        UpdatePanel();
        try
        {
            var data = await _dataService.GetAsync(cts.Token);
            if (data is null || cts.IsCancellationRequested)
            {
                return;
            }
            var (minerals, models) = await Task.Run(() =>
            {
                var draws = PlanetDistributionThresholds.Compute(data.Terrain.Data, data.Catalog);
                var minerals = PlanetMineral.FromDraws(draws, data.Catalog);
                var placement = new PlanetRockPlacement(data.Terrain, data.Catalog);
                return (minerals, data.MapModels(placement, minerals));
            }, cts.Token);
            _mineralKeys = minerals.Select(m => m.Key).ToList();
            Radius = data.Terrain.Radius;
            Places = data.MapPlaces();
            _position.Frame = data.Frame;
            if (Tiles?.Data != data)
            {
                Tiles?.Dispose();
                Tiles = new PlanetMapTiles(data, PlanetMapTiles.DefaultCacheRoot);
            }
            BuildContextFilters();
            BuildLayers();
            if (_summary.ContextVersion?.Key != data.GameVersion.Key)
            {
                // signatures lues en tâche de fond : le contexte est enregistré quand elles sont prêtes
                var infos = await data.MineralInfosAsync(minerals);
                cts.Token.ThrowIfCancellationRequested();
                await _store.SaveContextAsync(data.GameVersion, data.Terrain.Radius, data.Frame, data.MapPlaces(), models, infos, cts.Token);
                await RefreshSummaryAsync();
                Places = _summary.Places;
                BuildContextFilters();
                BuildLayers();
                UpdateSelection();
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
            UpdatePanel();
        }
    }

    /// <summary>Lieux, rayon et repère enregistrés : la carte s'affiche avant la lecture du p4k.</summary>
    private void ApplySummaryContext()
    {
        if (_summary.Radius > 0)
        {
            Radius = _summary.Radius;
        }
        Places = _summary.Places;
        BuildContextFilters();
        BuildLayers();
        if (_position.Frame is null && _summary.Frame is { } frame)
        {
            _position.Frame = frame;
        }
    }

    private async Task RefreshSummaryAsync()
    {
        try
        {
            _summary = await _store.GetSummaryAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Lecture de la base de la carte impossible");
            _summary = PlanetMapSummary.Empty;
        }
        UpdatePanel();
    }

    [RelayCommand]
    private void Start()
    {
        _compute.Start();
        UpdatePanel();
    }

    /// <summary>« Recalculer » du pied de Couches : tous les minerais de la version chargée.</summary>
    [RelayCommand]
    private void Recompute()
    {
        _compute.Start(recomputeAll: true);
        IsLayersOpen = false;
        UpdatePanel();
    }

    [RelayCommand]
    private void ToggleLayers() => IsLayersOpen = !IsLayersOpen;

    [RelayCommand]
    private void Stop() => _compute.Stop();

    [RelayCommand]
    private async Task SkipAsync()
    {
        var failed = FailedMineral();
        if (failed is not null)
        {
            await _compute.SkipAndContinueAsync(failed.Value.Key);
        }
    }

    private (string Key, string Message)? FailedMineral()
    {
        if (_compute.LastFailure is { Mineral.Length: > 0 } f)
        {
            return (f.Mineral, f.Message);
        }
        if (_compute.LastFailure is { } prep)
        {
            return ("", prep.Message);
        }
        var current = _dataService.CurrentVersion;
        var record = _summary.Minerals.FirstOrDefault(m => m.Status == PlanetMineralStatus.Failed && m.GameVersion.Key == current?.Key);
        return record is null ? null : (record.Key, record.Error ?? "");
    }

    /// <summary>Nom du minerai pour l'infobulle des amas de la carte.</summary>
    public string MineralLabel(string key) => MineralName(key);

    private string MineralName(string key) =>
        _mineralNames.TryGetValue(key, out var name) ? name : key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];

    /// <summary>Choisit l'état du panneau de calcul (maquette, section 6).</summary>
    private void UpdatePanel()
    {
        var current = _dataService.CurrentVersion;
        IsStopping = _compute.IsStopping;
        var total = _mineralKeys.Count > 0 ? _mineralKeys.Count : 19;
        var doneCurrent = current is null ? 0 : _summary.Minerals.Count(m => m.GameVersion.Key == current.Key && m.Status is PlanetMineralStatus.Done or PlanetMineralStatus.Skipped);
        PanelBadge = "";
        CanSkip = false;
        var last = _summary.Minerals.Where(m => m.Status == PlanetMineralStatus.Done).MaxBy(m => m.UpdatedUtc);
        ComputedFooter = last is null ? ""
            : $"Rochers calculés le {last.UpdatedUtc.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)} · {last.GameVersion.Label}";
        CanStart = current is not null;

        if (_compute.IsRunning)
        {
            Panel = PlanetComputePanel.Running;
            var p = _compute.Progress;
            var done = p?.Done ?? doneCurrent;
            var count = p?.Total ?? total;
            ProgressTitle = $"Calcul des rochers · {done} sur {count} minerais";
            ProgressValue = count == 0 ? 0 : 100.0 * done / count;
            ProgressTime = p is null ? "" : $"{FormatDuration(p.Elapsed)} · reste ≈ {FormatDuration(p.Remaining)}";
            var finished = p is { DoneKeys.Count: > 0 } ? " · finis : " + string.Join(", ", p.DoneKeys.Select(MineralName)) : "";
            ProgressDetail = IsStopping ? "Arrêt en cours…"
                : p?.Current is { } cur ? $"{MineralName(cur)} en cours{finished}"
                : $"Préparation : terrain et cellules gagnantes{finished}";
            return;
        }

        if (FailedMineral() is { } failure)
        {
            Panel = PlanetComputePanel.Failed;
            PanelTitle = "Échec du calcul";
            PanelBadge = failure.Key.Length > 0 ? MineralName(failure.Key) : "Préparation";
            IsBadgeDanger = true;
            var kept = doneCurrent > 0 ? $" Les {doneCurrent} minerais finis sont gardés." : "";
            PanelText = $"{failure.Message}{kept} Détail dans le journal de l'application.";
            PrimaryLabel = "Réessayer";
            CanSkip = failure.Key.Length > 0 && current is not null;
            return;
        }

        if (current is null)
        {
            var anyDone = _summary.Minerals.Any(m => m.Status == PlanetMineralStatus.Done);
            Panel = anyDone ? PlanetComputePanel.None : PlanetComputePanel.NoP4k;
            PanelTitle = "Aucun Data.p4k chargé";
            PanelText = "Choisissez une version du jeu dans la barre du haut : le calcul et le fond de carte lisent le Data.p4k.";
            PrimaryLabel = "Calculer les rochers de Nyx I";
            return;
        }

        var remainingCost = _mineralKeys.Count == 0 ? PlanetMineral.KnownCost : _mineralKeys
            .Where(k => !_summary.Minerals.Any(m => m.Key == k && m.GameVersion.Key == current.Key && m.Status is PlanetMineralStatus.Done or PlanetMineralStatus.Skipped))
            .Sum(k => new PlanetMineral(k, "", []).Cost);
        if (doneCurrent >= total)
        {
            Panel = PlanetComputePanel.None;
        }
        else if (doneCurrent > 0)
        {
            Panel = PlanetComputePanel.Stopped;
            PanelTitle = "Calcul arrêté";
            PanelBadge = $"{doneCurrent} sur {total}";
            IsBadgeDanger = false;
            var next = _mineralKeys.FirstOrDefault(k => !_summary.Minerals.Any(m => m.Key == k && m.GameVersion.Key == current.Key
                && m.Status is PlanetMineralStatus.Done or PlanetMineralStatus.Skipped));
            var nextText = next is null ? "" : $" ({MineralName(next)})";
            PanelText = $"Les {doneCurrent} minerais finis sont gardés et s'affichent. Le calcul reprend au minerai suivant{nextText} ; " +
                        $"reste environ {FormatDuration(PlanetMineral.Estimate(remainingCost + PlanetMineral.PreparationCost))}.";
            PrimaryLabel = "Reprendre le calcul";
        }
        else if (_summary.Minerals.FirstOrDefault(m => m.Status == PlanetMineralStatus.Done) is { } old)
        {
            Panel = PlanetComputePanel.NewVersion;
            PanelTitle = "Nouvelle version du jeu";
            PanelBadge = "À recalculer";
            IsBadgeDanger = false;
            PanelText = $"Les amas affichés ont été calculés pour {old.GameVersion.Label}. La version chargée est {current.Label} : les positions ont pu changer.";
            PrimaryLabel = $"Recalculer (≈ {FormatDuration(PlanetMineral.Estimate(remainingCost + PlanetMineral.PreparationCost))})";
        }
        else
        {
            Panel = PlanetComputePanel.ToCompute;
            PanelTitle = "Rochers de Nyx I à calculer";
            PanelText = $"Calculés sur ce PC à partir du Data.p4k ({current.Label}), une fois par version du jeu. Environ {FormatDuration(PlanetMineral.Estimate(remainingCost + PlanetMineral.PreparationCost))} ; " +
                        "la carte se remplit minerai par minerai.";
            PrimaryLabel = "Calculer les rochers de Nyx I";
        }
    }

    internal static string FormatDuration(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{Math.Max(0, (int)t.TotalSeconds)} s"
        : t.TotalMinutes < 60 ? $"{(int)Math.Round(t.TotalMinutes)} min"
        : $"{(int)t.TotalHours} h {t.Minutes:00}";
}
