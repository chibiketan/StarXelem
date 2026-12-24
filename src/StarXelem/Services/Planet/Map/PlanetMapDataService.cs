using Microsoft.Extensions.Logging;
using StarBreaker.Common;
using StarBreaker.DataCoreGenerated;
using StarXelem.Models;
using StarXelem.Services.Mining;

namespace StarXelem.Services.Planet.Map;

/// <summary>Lit les données de Nyx I dans le p4k sélectionné et les garde en mémoire tant que le p4k ne change pas.</summary>
public sealed class PlanetMapDataService : IPlanetMapDataService
{
    private readonly IP4kService _p4kService;
    private readonly IMineralSignatureExtractor _signatureExtractor;
    private readonly ILogger<PlanetMapDataService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private PlanetMapData? _data;

    public PlanetMapDataService(IP4kService p4kService, IMineralSignatureExtractor signatureExtractor, ILogger<PlanetMapDataService> logger)
    {
        _p4kService = p4kService;
        _signatureExtractor = signatureExtractor;
        _logger = logger;
        _p4kService.SelectedP4KFileChanged += (_, _) => OnP4kChanged();
        _p4kService.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IP4kService.FileLoadState))
            {
                OnP4kChanged();
            }
        };
    }

    /// <inheritdoc />
    public PlanetGameVersion? CurrentVersion =>
        _p4kService.FileLoadState == P4kService.P4kFileLoadState.CacheLoaded ? PlanetGameVersions.From(_p4kService.SelectedP4KFile) : null;

    /// <inheritdoc />
    public event EventHandler? CurrentVersionChanged;

    /// <inheritdoc />
    public async Task<PlanetMapData?> GetAsync(CancellationToken cancellationToken = default)
    {
        var version = CurrentVersion;
        if (version is null)
        {
            return null;
        }
        if (_data?.GameVersion == version)
        {
            return _data;
        }
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_data?.GameVersion == version)
            {
                return _data;
            }
            _data = null;
            var data = await Task.Run(() => LoadAsync(version, cancellationToken), cancellationToken).ConfigureAwait(false);
            if (CurrentVersion == version)
            {
                _data = data;
            }
            PlanetMemory.Release();
            return data;
        }
        finally
        {
            _lock.Release();
        }
    }

    private void OnP4kChanged()
    {
        if (_data is not null && _data.GameVersion != CurrentVersion)
        {
            _data = null;
        }
        CurrentVersionChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<PlanetMapData> LoadAsync(PlanetGameVersion version, CancellationToken cancellationToken)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var planet = PlanetId.Nyx1;
        var source = new PlanetFileSource(_p4kService.RawP4kFile);
        var ale = PlanetTerrainLoader.ReadAle(source, planet);
        cancellationToken.ThrowIfCancellationRequested();
        var data = PlanetTerrainLoader.Load(source, planet, ale);
        cancellationToken.ThrowIfCancellationRequested();

        var raw = PlanetPoiReader.Read(source, planet, ale.TerrainRadius);
        var presets = new Dictionary<string, PlanetStarMapPreset?>(StringComparer.OrdinalIgnoreCase);
        foreach (var guid in raw.Select(p => p.StarMapRecordGuid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var record = await _p4kService.GetRecordWithSpecificDepth(new CigGuid(guid), 1).ConfigureAwait(false);
            var name = record is null ? "?" : record.RecordName[(record.RecordName.IndexOf('.') + 1)..];
            presets[guid] = record?.Data switch
            {
                StarMapPreset sp => new PlanetStarMapPreset(name, sp.visibilitySettings?.hideInStarmap ?? true),
                StarMapObject so => new PlanetStarMapPreset(name, so.hideInStarmap),
                _ => null,
            };
        }
        var places = PlanetPoiReader.ResolvePresets(raw, g => presets.GetValueOrDefault(g));

        var (a, b) = PlanetTerrainLoader.FitLandFromPlaces(data, places.Select(p => (p.X, p.Y, p.Z)), ale.TerrainRadius);
        data.Land = PlanetTerrainLoader.ComputeLand(data, a, b);
        var frame = PlanetFrame.ReadNyx1(source);
        var catalog = PlanetGeoCatalog.Load(source);
        _logger.LogInformation("Données de Nyx I lues pour {Version} : {Places} lieux en {Seconds:F1} s", version.Label, places.Count, sw.Elapsed.TotalSeconds);
        var rocks = new RetryableLazy<IReadOnlyList<MineableRockSignature>>(() => Task.Run(async () =>
        {
            var t = System.Diagnostics.Stopwatch.StartNew();
            var list = await _signatureExtractor.ExtractRocksAsync(CancellationToken.None).ConfigureAwait(false);
            _logger.LogInformation("Signatures des rochers minables lues : {Rocks} rochers en {Seconds:F1} s", list.Count, t.Elapsed.TotalSeconds);
            return list;
        }, CancellationToken.None));
        return new PlanetMapData(version, source, new PlanetTerrain(data), catalog, places, frame, a, b, rocks);
    }
}

/// <summary>Mode conception : aucune donnée.</summary>
public sealed class DesignPlanetMapDataService : IPlanetMapDataService
{
    public PlanetGameVersion? CurrentVersion => null;

    public event EventHandler? CurrentVersionChanged
    {
        add { }
        remove { }
    }

    public Task<PlanetMapData?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult<PlanetMapData?>(null);
}
