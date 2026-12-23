using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Planet.Map;

/// <summary>Calcul des rochers de Nyx I en tâche de fond (cellules gagnantes, placement, confiance), minerai par minerai.</summary>
public sealed class PlanetRockComputeService : IPlanetRockComputeService
{
    private readonly IPlanetMapDataService _dataService;
    private readonly IPlanetMapStore _store;
    private readonly ILogger<PlanetRockComputeService> _logger;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;

    public PlanetRockComputeService(IPlanetMapDataService dataService, IPlanetMapStore store, ILogger<PlanetRockComputeService> logger)
    {
        _dataService = dataService;
        _store = store;
        _logger = logger;
    }

    public bool IsRunning { get; private set; }

    public bool IsStopping { get; private set; }

    public PlanetComputeProgress? Progress { get; private set; }

    public PlanetComputeFailure? LastFailure { get; private set; }

    public event EventHandler? StateChanged;

    public event EventHandler<string>? MineralSaved;

    public bool Start(bool recomputeAll = false)
    {
        lock (_gate)
        {
            if (IsRunning)
            {
                return false;
            }
            IsRunning = true;
            IsStopping = false;
            LastFailure = null;
            Progress = null;
            _cts = new CancellationTokenSource();
        }
        var token = _cts.Token;
        _ = Task.Run(async () =>
        {
            await RunAsync(recomputeAll, token).ConfigureAwait(false);
            // après le calcul, et non à sa fin : les cellules gagnantes ne sont plus utilisées
            PlanetMemory.Release();
        });
        Raise();
        return true;
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (!IsRunning || IsStopping)
            {
                return;
            }
            IsStopping = true;
            _cts?.Cancel();
        }
        Raise();
    }

    public async Task SkipAndContinueAsync(string mineral)
    {
        var version = _dataService.CurrentVersion;
        if (version is null || IsRunning)
        {
            return;
        }
        await _store.MarkMineralAsync(new PlanetMineralRecord(mineral, version, PlanetMineralStatus.Skipped, DateTime.UtcNow, 0, 0, 0, null)).ConfigureAwait(false);
        Start();
    }

    private async Task RunAsync(bool recomputeAll, CancellationToken token)
    {
        var sw = Stopwatch.StartNew();
        string? current = null;
        try
        {
            var data = await _dataService.GetAsync(token).ConfigureAwait(false)
                       ?? throw new InvalidOperationException("Aucun Data.p4k chargé.");
            var version = data.GameVersion;
            var terrain = data.Terrain;
            var draws = PlanetDistributionThresholds.Compute(terrain.Data, data.Catalog);
            var minerals = PlanetMineral.FromDraws(draws, data.Catalog);
            var summary = await _store.GetSummaryAsync(token).ConfigureAwait(false);
            var finished = summary.Minerals
                .Where(m => !recomputeAll && m.GameVersion.Key == version.Key && m.Status is PlanetMineralStatus.Done or PlanetMineralStatus.Skipped)
                .Select(m => m.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var todo = minerals.Where(m => !finished.Contains(m.Key)).ToList();
            var doneKeys = new List<string>();
            var doneBefore = minerals.Count - todo.Count;

            // estimation : durée relative de l'étape 4, recalée sur la vitesse mesurée
            var remainingCost = PlanetMineral.PreparationCost + todo.Sum(m => m.Cost);
            var doneCost = 0.0;
            void Report()
            {
                var rate = doneCost > 0 ? sw.Elapsed.TotalSeconds / doneCost : PlanetMineral.Estimate(1).TotalSeconds;
                Progress = new PlanetComputeProgress(doneBefore + doneKeys.Count, minerals.Count, current, sw.Elapsed,
                    TimeSpan.FromSeconds(Math.Max(0, remainingCost * rate)), doneKeys.ToArray());
                Raise();
            }
            Report();
            if (todo.Count == 0)
            {
                return;
            }

            var placement = new PlanetRockPlacement(terrain, data.Catalog) { MaxParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
            // les signatures ne changent pas tant que la version du jeu est la même : les relire garderait environ 730 Mo en mémoire
            var infos = summary.ContextVersion?.Key == version.Key && summary.MineralInfos.Count > 0
                ? summary.MineralInfos
                : await data.MineralInfosAsync(minerals).ConfigureAwait(false);
            await _store.SaveContextAsync(version, terrain.Radius, data.Frame, data.MapPlaces(), data.MapModels(placement, minerals), infos, token).ConfigureAwait(false);
            var tags = new PlanetBiomeTags(terrain, data.Catalog);
            var winners = PlanetCellWinners.ComputeSet(terrain, draws, data.Catalog.ResourceZones(data.Terrain.Data.Ale), tags,
                placement.CellFilter(todo.SelectMany(m => m.Draws)), token);
            PlanetMemory.Release();
            _logger.LogInformation("Rochers de Nyx I : {Cells} cellules gagnantes à étudier en {Seconds:F0} s", winners.Count, sw.Elapsed.TotalSeconds);
            remainingCost -= PlanetMineral.PreparationCost;
            doneCost += PlanetMineral.PreparationCost;

            foreach (var mineral in todo)
            {
                token.ThrowIfCancellationRequested();
                current = mineral.Key;
                Report();
                var t = Stopwatch.StartNew();
                try
                {
                    var (record, clusters) = ComputeMineral(placement, d => winners.Of(d.Index), mineral, version, token);
                    await _store.SaveMineralAsync(record, clusters, token).ConfigureAwait(false);
                    _logger.LogInformation("Rochers de Nyx I : {Mineral}, {Clusters} amas ({WithRule} avec la règle) en {Seconds:F0} s",
                        mineral.Key, record.Clusters, record.ClustersWithRule, t.Elapsed.TotalSeconds);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _logger.LogError(e, "Échec du calcul des rochers de {Mineral}", mineral.Key);
                    await _store.MarkMineralAsync(new PlanetMineralRecord(mineral.Key, version, PlanetMineralStatus.Failed, DateTime.UtcNow, 0, 0, 0, e.Message),
                        CancellationToken.None).ConfigureAwait(false);
                    LastFailure = new PlanetComputeFailure(mineral.Key, e.Message);
                    return;
                }
                doneKeys.Add(mineral.Key);
                remainingCost -= mineral.Cost;
                doneCost += mineral.Cost;
                current = null;
                MineralSaved?.Invoke(this, mineral.Key);
                Report();
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Calcul des rochers de Nyx I arrêté après {Seconds:F0} s", sw.Elapsed.TotalSeconds);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Échec de la préparation du calcul des rochers");
            LastFailure = new PlanetComputeFailure(current ?? "", e.Message);
        }
        finally
        {
            lock (_gate)
            {
                IsRunning = false;
                IsStopping = false;
                _cts?.Dispose();
                _cts = null;
            }
            if (Progress is not null)
            {
                Progress = Progress with { Current = null, Elapsed = sw.Elapsed };
            }
            Raise();
        }
    }

    /// <summary>Rochers d'un minerai, regroupés en amas (une cellule gagnante = un amas), avec leur confiance.</summary>
    internal static (PlanetMineralRecord Record, List<PlanetMapCluster> Clusters) ComputeMineral(PlanetRockPlacement placement,
        IReadOnlyList<PlanetWinningCell> cells, PlanetMineral mineral, PlanetGameVersion version, CancellationToken token) =>
        ComputeMineral(placement, _ => cells, mineral, version, token);

    /// <summary>Cellules placées à la fois pour un minerai.</summary>
    private const int CellsPerBatch = 1 << 16;

    /// <summary>Comme <see cref="CellsPerBatch"/> pour les petits cristaux (niveau 7 et plus), qui ont jusqu'à 340 points par cellule.</summary>
    private const int SmallRockCellsPerBatch = 1 << 13;

    /// <param name="cellsOf">Cellules gagnées par une distribution (celles des autres sont ignorées).</param>
    internal static (PlanetMineralRecord Record, List<PlanetMapCluster> Clusters) ComputeMineral(PlanetRockPlacement placement,
        Func<PlanetDistributionDraw, IEnumerable<PlanetWinningCell>> cellsOf, PlanetMineral mineral, PlanetGameVersion version, CancellationToken token)
    {
        var clusters = new List<PlanetMapCluster>();
        long rocksCount = 0;
        foreach (var draw in mineral.Draws)
        {
            // par paquets : les 2,6 millions de rochers de la glacosite ne sont jamais tous en mémoire
            var first = clusters.Count;
            var batch = placement.Levels(draw.Distribution).Any(l => l >= 7) ? SmallRockCellsPerBatch : CellsPerBatch;
            foreach (var cells in cellsOf(draw).Where(c => c.Distribution == draw.Index).Chunk(batch))
            {
                PlanetMemory.ReclaimIfNeeded();
                var rocks = placement.Place(draw, cells, cancellationToken: token);
                if (rocks.Length == 0)
                {
                    continue;
                }
                var confidence = placement.Confidence(draw, cells, rocks, token);
                rocksCount += rocks.Count(r => r.WithoutRule);
                foreach (var g in rocks.GroupBy(r => (r.Face, r.Cx, r.Cy)))
                {
                    var with = g.Where(r => r.WithRule).ToArray();
                    var without = g.Where(r => r.WithoutRule).ToArray();
                    // position de l'amas affiché : celle de la liste avec la règle, sinon celle de la liste sans la règle
                    var c = placement.Clusters(with.Length > 0 ? with : without)[0];
                    clusters.Add(new PlanetMapCluster(mineral.Key, g.Key.Face, g.Key.Cx, g.Key.Cy, c.X, c.Y, c.Z, c.Latitude, c.Longitude, c.Altitude,
                        without.Length, with.Length, c.SlopeDeg, c.DrawRatio, confidence.GetValueOrDefault(g.Key, PlanetRockConfidence.Weak),
                        without.Select(r => r.Model).ToArray(), with.Select(r => r.Model).ToArray()));
                }
            }
            clusters.Sort(first, clusters.Count - first,
                Comparer<PlanetMapCluster>.Create((x, y) => (x.Face, x.Cy, x.Cx).CompareTo((y.Face, y.Cy, y.Cx))));
        }
        var record = new PlanetMineralRecord(mineral.Key, version, PlanetMineralStatus.Done, DateTime.UtcNow, clusters.Count(c => c.Rocks > 0),
            clusters.Count(c => c.RocksWithRule > 0), rocksCount, null);
        return (record, clusters);
    }

    private void Raise() => StateChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Mode conception : aucun calcul.</summary>
public sealed class DesignPlanetRockComputeService : IPlanetRockComputeService
{
    public bool IsRunning => false;

    public bool IsStopping => false;

    public PlanetComputeProgress? Progress => null;

    public PlanetComputeFailure? LastFailure => null;

    public event EventHandler? StateChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<string>? MineralSaved
    {
        add { }
        remove { }
    }

    public bool Start(bool recomputeAll = false) => false;

    public void Stop()
    {
    }

    public Task SkipAndContinueAsync(string mineral) => Task.CompletedTask;
}
