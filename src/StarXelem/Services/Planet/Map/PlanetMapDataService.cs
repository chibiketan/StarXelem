using Microsoft.Extensions.Logging;
using StarXelem.Services.Mining;

namespace StarXelem.Services.Planet.Map;

/// <summary>Lit les données de Nyx I dans le p4k sélectionné et les garde en mémoire tant que le p4k ne change pas.</summary>
public sealed class PlanetMapDataService : IPlanetMapDataService
{
    private readonly IP4kService _p4kService;
    private readonly PlanetMapDataLoader _loader;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private PlanetMapData? _data;

    public PlanetMapDataService(IP4kService p4kService, IMineralSignatureExtractor signatureExtractor, ILogger<PlanetMapDataService> logger)
    {
        _p4kService = p4kService;
        _loader = new PlanetMapDataLoader(p4kService, signatureExtractor, logger);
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
            var data = await Task.Run(() => _loader.LoadAsync(version, cancellationToken), cancellationToken).ConfigureAwait(false);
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
}
