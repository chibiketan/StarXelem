using System.Diagnostics;
using Microsoft.Extensions.Logging;
using StarBreaker.Common;
using StarBreaker.DataCoreGenerated;
using StarXelem.Services.Mining;

namespace StarXelem.Services.Planet.Map;

/// <summary>Lecture de Nyx I dans le p4k : terrain, lieux, catalogue et repère tournant.</summary>
internal sealed class PlanetMapDataLoader(IP4kService p4kService, IMineralSignatureExtractor signatureExtractor, ILogger logger)
{
    /// <summary>Lit toute la planète (environ 10 s). Le p4k doit être ouvert ; les signatures des rochers ne sont lues qu'à la demande.</summary>
    /// <param name="version">Version du jeu à inscrire dans les données.</param>
    public async Task<PlanetMapData> LoadAsync(PlanetGameVersion version, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var planet = PlanetId.Nyx1;
        var source = new PlanetFileSource(p4kService.RawP4kFile);
        var ale = PlanetTerrainLoader.ReadAle(source, planet);
        cancellationToken.ThrowIfCancellationRequested();
        var data = PlanetTerrainLoader.Load(source, planet, ale);
        cancellationToken.ThrowIfCancellationRequested();

        var raw = PlanetPoiReader.Read(source, planet, ale.TerrainRadius);
        var presets = new Dictionary<string, PlanetStarMapPreset?>(StringComparer.OrdinalIgnoreCase);
        foreach (var guid in raw.Select(p => p.StarMapRecordGuid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var record = await p4kService.GetRecordWithSpecificDepth(new CigGuid(guid), 1).ConfigureAwait(false);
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
        logger.LogInformation("Données de Nyx I lues pour {Version} : {Places} lieux en {Seconds:F1} s", version.Label, places.Count, sw.Elapsed.TotalSeconds);
        var rocks = new RetryableLazy<IReadOnlyList<MineableRockSignature>>(() => Task.Run(async () =>
        {
            var t = Stopwatch.StartNew();
            var list = await signatureExtractor.ExtractRocksAsync(CancellationToken.None).ConfigureAwait(false);
            logger.LogInformation("Signatures des rochers minables lues : {Rocks} rochers en {Seconds:F1} s", list.Count, t.Elapsed.TotalSeconds);
            return list;
        }, CancellationToken.None));
        return new PlanetMapData(version, source, new PlanetTerrain(data), catalog, places, frame, a, b, rocks);
    }
}
