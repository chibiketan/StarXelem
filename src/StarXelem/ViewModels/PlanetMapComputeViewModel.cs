using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;

namespace StarXelem.ViewModels;

/// <summary>Panneau de calcul des rochers : états, avancement, et pied du menu « Couches ».</summary>
public sealed partial class PlanetMapComputeViewModel : ObservableObject
{
    private readonly IPlanetRockComputeService _compute;
    private readonly IPlanetMapDataService _dataService;
    private readonly PlanetMapSession _session;

    public PlanetMapComputeViewModel(IPlanetRockComputeService compute, IPlanetMapDataService dataService, PlanetMapSession session)
    {
        _compute = compute;
        _dataService = dataService;
        _session = session;
        _compute.StateChanged += (_, _) => Dispatcher.UIThread.Post(Update);
    }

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

    [RelayCommand]
    private void Start()
    {
        _compute.Start();
        Update();
    }

    /// <summary>Refait le calcul de tous les minerais de la version chargée.</summary>
    public void RecomputeAll()
    {
        _compute.Start(recomputeAll: true);
        Update();
    }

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
        var current = _dataService.CurrentVersion;
        if (_compute.LastFailure is { } failure && failure.GameVersion == current)
        {
            return (failure.Mineral, failure.Message);
        }
        var record = _session.Summary.Minerals.FirstOrDefault(m => m.Status == PlanetMineralStatus.Failed && m.GameVersion.Key == current?.Key);
        return record is null ? null : (record.Key, record.Error ?? "");
    }

    /// <summary>Choisit l'état du panneau de calcul (maquette, section 6).</summary>
    public void Update()
    {
        var current = _dataService.CurrentVersion;
        IsStopping = _compute.IsStopping;
        var total = _session.MineralKeys.Count > 0 ? _session.MineralKeys.Count : PlanetMineral.KnownCount;
        var finishedKeys = _session.Summary.FinishedMinerals(current);
        PanelBadge = "";
        CanSkip = false;
        var last = _session.Summary.Minerals.Where(m => m.Status == PlanetMineralStatus.Done).MaxBy(m => m.UpdatedUtc);
        ComputedFooter = last is null ? ""
            : $"Rochers calculés le {last.UpdatedUtc.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)} · {last.GameVersion.Label}";
        CanStart = current is not null;

        if (_compute.IsRunning)
        {
            ShowRunning(finishedKeys.Count, total);
        }
        else if (FailedMineral() is { } failure)
        {
            ShowFailed(failure.Key, failure.Message, finishedKeys.Count, current is not null);
        }
        else if (current is null)
        {
            Panel = last is not null ? PlanetComputePanel.None : PlanetComputePanel.NoP4k;
            PanelTitle = "Aucun Data.p4k chargé";
            PanelText = "Choisissez une version du jeu dans la barre du haut : le calcul et le fond de carte lisent le Data.p4k.";
            PrimaryLabel = "Calculer les rochers de Nyx I";
        }
        else if (finishedKeys.Count >= total)
        {
            Panel = PlanetComputePanel.None;
        }
        else
        {
            ShowIncomplete(current, finishedKeys, total);
        }
    }

    private void ShowRunning(int doneCurrent, int total)
    {
        Panel = PlanetComputePanel.Running;
        var p = _compute.Progress;
        var done = p?.Done ?? doneCurrent;
        var count = p?.Total ?? total;
        ProgressTitle = $"Calcul des rochers · {done} sur {count} minerais";
        ProgressValue = count == 0 ? 0 : 100.0 * done / count;
        ProgressTime = p is null ? "" : $"{FormatDuration(p.Elapsed)} · reste ≈ {FormatDuration(p.Remaining)}";
        var finished = p is { DoneKeys.Count: > 0 } ? " · finis : " + string.Join(", ", p.DoneKeys.Select(_session.MineralName)) : "";
        ProgressDetail = IsStopping ? "Arrêt en cours…"
            : p?.Current is { } key ? $"{_session.MineralName(key)} en cours{finished}"
            : $"Préparation : terrain et cellules gagnantes{finished}";
    }

    private void ShowFailed(string mineral, string message, int doneCurrent, bool hasVersion)
    {
        Panel = PlanetComputePanel.Failed;
        PanelTitle = "Échec du calcul";
        PanelBadge = mineral.Length > 0 ? _session.MineralName(mineral) : "Préparation";
        IsBadgeDanger = true;
        var kept = doneCurrent > 0 ? $" Les {doneCurrent} minerais finis sont gardés." : "";
        PanelText = $"{message}{kept} Détail dans le journal de l'application.";
        PrimaryLabel = "Réessayer";
        CanSkip = mineral.Length > 0 && hasVersion;
    }

    /// <summary>Il manque des minerais pour la version chargée : calcul arrêté en route, fait pour une autre version, ou jamais lancé.</summary>
    private void ShowIncomplete(PlanetGameVersion current, IReadOnlyCollection<string> finishedKeys, int total)
    {
        var remainingKeys = _session.MineralKeys.Where(k => !finishedKeys.Contains(k)).ToList();
        var remainingCost = PlanetMineral.PreparationCost + (_session.MineralKeys.Count == 0 ? PlanetMineral.KnownCost : remainingKeys.Sum(PlanetMineral.CostOf));
        var remainingTime = FormatDuration(PlanetMineral.Estimate(remainingCost));
        if (finishedKeys.Count > 0)
        {
            Panel = PlanetComputePanel.Stopped;
            PanelTitle = "Calcul arrêté";
            PanelBadge = $"{finishedKeys.Count} sur {total}";
            IsBadgeDanger = false;
            var nextText = remainingKeys.Count == 0 ? "" : $" ({_session.MineralName(remainingKeys[0])})";
            PanelText = $"Les {finishedKeys.Count} minerais finis sont gardés et s'affichent. Le calcul reprend au minerai suivant{nextText} ; " +
                        $"reste environ {remainingTime}.";
            PrimaryLabel = "Reprendre le calcul";
        }
        else if (_session.Summary.Minerals.FirstOrDefault(m => m.Status == PlanetMineralStatus.Done) is { } old)
        {
            Panel = PlanetComputePanel.NewVersion;
            PanelTitle = "Nouvelle version du jeu";
            PanelBadge = "À recalculer";
            IsBadgeDanger = false;
            PanelText = $"Les amas affichés ont été calculés pour {old.GameVersion.Label}. La version chargée est {current.Label} : les positions ont pu changer.";
            PrimaryLabel = $"Recalculer (≈ {remainingTime})";
        }
        else
        {
            Panel = PlanetComputePanel.ToCompute;
            PanelTitle = "Rochers de Nyx I à calculer";
            PanelText = $"Calculés sur ce PC à partir du Data.p4k ({current.Label}), une fois par version du jeu. Environ {remainingTime} ; la carte se remplit minerai par minerai.";
            PrimaryLabel = "Calculer les rochers de Nyx I";
        }
    }

    private static string FormatDuration(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{Math.Max(0, (int)t.TotalSeconds)} s"
        : t.TotalMinutes < 60 ? $"{(int)Math.Round(t.TotalMinutes)} min"
        : $"{(int)t.TotalHours} h {t.Minutes:00}";
}
