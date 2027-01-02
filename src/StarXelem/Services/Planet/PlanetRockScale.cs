namespace StarXelem.Services.Planet;

/// <summary>
/// Échelle que le jeu donne à chaque rocher (exe LIVE 5.0.205.51942, <c>0x142b11b40</c>) : elle ne dépend que de la graine du point et de
/// l'affleurement, donc un rocher garde toujours la même taille. Vérifiée le 2027-01-02 sur des rochers mesurés en jeu.
/// </summary>
public static class PlanetRockScale
{
    private const uint DrawXor = 0x632be5ab;

    /// <summary>Paliers de l'échelle à la création du rocher (<c>0x142a5c090</c>) : 63 pas de 4 octaves, de 1/4 à 4.</summary>
    private const int Steps = 63;
    private const double StepsPerOctave = Steps / 4d;

    /// <summary>Échelle d'un rocher, arrondie au palier du jeu.</summary>
    /// <param name="seed">Graine du point (<see cref="PlanetRock.Seed"/>).</param>
    /// <param name="aggregate">Affleurement au point (<see cref="PlanetRock.Aggregate"/>).</param>
    public static double Of(PlanetGeoAsset asset, uint seed, double aggregate)
    {
        var influence = asset.BedrockPointOfMaxInfluence;
        var bedrock = Math.Clamp(aggregate - asset.AggregateSize, 0, influence) / Math.Max(influence, .001);
        var draw = PlanetCellDraw.U(unchecked(seed + 8) ^ DrawXor);
        var t = bedrock * (1 - asset.BedrockScaleRatio) + draw * asset.BedrockScaleRatio;
        return Round(asset.RandomScaleMin + (asset.RandomScaleMax - asset.RandomScaleMin) * t);
    }

    /// <summary>Palier le plus proche, en échelle logarithmique (4,5 % entre deux paliers).</summary>
    public static double Round(double scale)
    {
        var step = Math.Clamp(Math.Floor((Math.Log2(scale) + 2) * StepsPerOctave + .5), 0, Steps);
        return Math.Pow(2, step / StepsPerOctave - 2);
    }
}
