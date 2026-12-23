using StarXelem.Models;

namespace StarXelem.Services.Planet.Map;

/// <summary>Charge les données de Nyx I (terrain, lieux, repère) depuis le p4k sélectionné, une fois par version du jeu.</summary>
public interface IPlanetMapDataService
{
    /// <summary>Version du jeu du p4k sélectionné, ou null s'il n'est pas encore chargé.</summary>
    PlanetGameVersion? CurrentVersion { get; }

    /// <summary>Change quand un autre p4k est choisi ou quand le p4k sélectionné finit de se charger.</summary>
    event EventHandler? CurrentVersionChanged;

    /// <summary>Données du p4k sélectionné (lues au premier appel, environ 5 s), ou null si aucun p4k n'est chargé.</summary>
    Task<PlanetMapData?> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>Helpers de version.</summary>
public static class PlanetGameVersions
{
    /// <summary>Version d'un p4k : clé = canal et numéro de changement, libellé = canal et version (« LIVE 5.0.205.33738 »).</summary>
    public static PlanetGameVersion? From(P4kFileModel? file)
    {
        var data = file?.Manifest?.Data;
        if (file is null || string.IsNullOrEmpty(data?.RequestedP4ChangeNum))
        {
            return null;
        }
        var label = string.IsNullOrEmpty(data.Version) ? $"{file.ChannelName} {data.Branch}-{data.RequestedP4ChangeNum}" : $"{file.ChannelName} {data.Version}";
        return new PlanetGameVersion($"{file.ChannelName}:{data.RequestedP4ChangeNum}", label);
    }
}
