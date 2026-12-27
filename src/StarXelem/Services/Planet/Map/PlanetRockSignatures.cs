using StarXelem.Services.Mining;

namespace StarXelem.Services.Planet.Map;

/// <summary>Choix de la signature des rochers de Nyx I parmi les rochers minables du p4k.</summary>
public static class PlanetRockSignatures
{
    /// <summary>Signature de tous les rochers à miner à pied, sur Nyx I comme ailleurs.</summary>
    public const int Fps = 3000;

    /// <summary>Signature de tous les rochers à miner en véhicule, sur Nyx I comme ailleurs.</summary>
    public const int GroundVehicle = 4000;

    /// <summary>
    /// Signature par minerai : celle du rocher propre à Nyx I (<see cref="MineralSignatureSelection.IsNyx1Rock"/>) s'il en existe un, sinon celle du
    /// premier rocher trouvé.
    /// </summary>
    public static IReadOnlyList<PlanetMapMineralInfo> Pick(IEnumerable<MineableRockSignature> rocks, IEnumerable<string> keys)
    {
        var all = rocks.ToList();
        var result = new List<PlanetMapMineralInfo>();
        foreach (var key in keys)
        {
            var candidates = all.Where(r => string.Equals(r.Signature.MineralKey, key, StringComparison.OrdinalIgnoreCase)).ToList();
            var chosen = candidates.FirstOrDefault(r => MineralSignatureSelection.IsNyx1Rock(r.RecordName)) ?? candidates.FirstOrDefault();
            if (chosen is not null)
            {
                result.Add(new PlanetMapMineralInfo(key, chosen.Signature.BaseSignature));
            }
        }
        return result;
    }
}
