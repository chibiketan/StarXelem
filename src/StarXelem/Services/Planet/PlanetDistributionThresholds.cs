namespace StarXelem.Services.Planet;

/// <summary>Une distribution de la planète, avec son rang global (il entre dans le hachage du tirage : <c>h + 29 × rang</c>).</summary>
/// <param name="Index">Rang dans la liste à plat de toutes les distributions de toutes les ressources, étiquettes comprises.</param>
/// <param name="Resource">Ressource qui porte la distribution.</param>
/// <param name="Distribution">La distribution.</param>
/// <param name="Threshold">Seuil p du tirage au centre d'une face (corrigé ensuite de la déformation du cube).</param>
public sealed record PlanetDistributionDraw(int Index, PlanetResourceDistribution Resource, PlanetDistribution Distribution, double Threshold)
{
    public bool IsGeology => Distribution.DistType == "eGeology";

    public bool IsSoil => Distribution.DistType == "eSubstate";

    public bool IsTagSet => Distribution.DistType == "eTagSet";

    /// <summary>Distribution sans classe d'entité (<c>entityClass</c> nulle) : plantes et décor.</summary>
    public bool HasNullEntityClass => string.IsNullOrEmpty(Distribution.EntityClass) || Distribution.EntityClass.StartsWith("00000000", StringComparison.Ordinal);
}

/// <summary>
/// Seuil p du tirage de chaque distribution : <c>p = D / max(1, N·(1 − exp(−C/N)))</c>, avec D la densité du fichier,
/// N = (1000 / 7,6294)² cellules par km² et C le nombre de rochers candidats par km² (annexe A du rapport).
/// </summary>
/// <remarks>
/// Portage exact de <c>rmip.py</c> (fonctions <c>Rset</c>, <c>infl</c>, <c>prob</c>, <c>histo(6, 0)</c>), vérifié sur les 26 seuils de
/// <c>ri2.json</c> et <c>tags.json</c>. Règles retrouvées :
/// <list type="bullet">
/// <item>modèles écartés : couvre-sol si la distribution n'a pas de classe d'entité, sinon tout modèle non minable ;</item>
/// <item>distribution de géologie : C de sa géologie ; sol et étiquettes : moyenne des 4 géologies, pondérée par leur part de la carte
/// (eau comprise) ;</item>
/// <item>affleurement parcouru par pas de 0,1 en simple précision.</item>
/// </list>
/// </remarks>
public static class PlanetDistributionThresholds
{
    /// <summary>Cellules par km² (cellule de 2 000 000 / 2¹⁸ = 7,62939453125 m).</summary>
    public const double CellsPerKm2 = 1000 / 7.62939453125 * (1000 / 7.62939453125);

    /// <summary>Toutes les distributions de la planète, à plat, avec leur seuil.</summary>
    public static IReadOnlyList<PlanetDistributionDraw> Compute(PlanetTerrainData data, PlanetGeoCatalog catalog)
    {
        var ale = data.Ale;
        var hist = PlanetHistogram(data);

        // part de chaque géologie sur toute la carte (octet 2 de _geo_soil_type, eau comprise)
        var geoParts = new double[4];
        foreach (var g in data.Geology)
        {
            geoParts[g]++;
        }
        for (var g = 0; g < 4; g++)
        {
            geoParts[g] /= data.Geology.Length;
        }

        var result = new List<PlanetDistributionDraw>();
        var index = 0;
        foreach (var r in ale.ResourceDistributions)
        {
            foreach (var d in r.Distributions)
            {
                var draw = new PlanetDistributionDraw(index++, r, d, 0);
                Func<PlanetGeoAsset, bool> excluded = draw.HasNullEntityClass ? a => a.GroundCover : a => a.PromotionType != "eMineable";
                double c;
                if (draw.IsGeology && catalog.Geologies.TryGetValue(d.DistGuid, out var own))
                {
                    c = CandidatesPerKm2(own, catalog, d, hist, excluded);
                }
                else
                {
                    // np.dot sur 4 valeurs
                    c = 0;
                    for (var g = 0; g < ale.GeologySetGuids.Count; g++)
                    {
                        c += geoParts[g] * CandidatesPerKm2(catalog.Geologies[ale.GeologySetGuids[g]], catalog, d, hist, excluded);
                    }
                }
                result.Add(draw with { Threshold = Probability(c, d.Density) });
            }
        }
        return result;
    }

    /// <summary>Histogramme de l'affleurement sur la planète : histogramme de chaque écosystème × sa part de <c>splatMap</c>.</summary>
    public static double[] PlanetHistogram(PlanetTerrainData data)
    {
        var n = data.EcoAggregateHistogram.Length;
        var share = new double[n];
        foreach (var e in data.Ale.EcoIndex)
        {
            share[e]++;
        }
        var hist = new double[10];
        for (var e = 0; e < n; e++)
        {
            var s = share[e] / data.Ale.EcoIndex.Length;
            for (var b = 0; b < 10; b++)
            {
                hist[b] += data.EcoAggregateHistogram[e][b] * s;
            }
        }
        return hist;
    }

    /// <summary><c>prob</c> : seuil d'après les candidats par km² et la densité.</summary>
    public static double Probability(double candidatesPerKm2, double density) =>
        density / Math.Max(1, CellsPerKm2 * (1 - Math.Exp(-candidatesPerKm2 / CellsPerKm2)));

    /// <summary><c>Rset</c> : rochers candidats par km² d'un jeu de géologie pour une distribution.</summary>
    public static double CandidatesPerKm2(PlanetGeologySet set, PlanetGeoCatalog catalog, PlanetDistribution d, double[] hist, Func<PlanetGeoAsset, bool> excluded)
    {
        var probs = set.SizeProbabilities.Take(16).ToArray();
        var n = probs.Length;
        var assets = set.ScatteredAssets.Select(a => catalog.Assets.GetValueOrDefault(a)).OfType<PlanetGeoAsset>().ToList();
        int SizeClass(PlanetGeoAsset a) => Math.Min(Math.Max((int)((float)n * (float)a.AggregateSize), 0), n - 1);

        var count = new int[n];
        foreach (var a in assets.Where(a => !a.GroundCover))
        {
            count[SizeClass(a)]++;
        }

        var total = 0.0;
        foreach (var a in assets)
        {
            var size = a.Size;
            var k = SizeClass(a);
            if (!(d.AssetSizeMin <= size && size <= d.AssetSizeMax) || excluded(a) || count[k] == 0)
            {
                continue;
            }
            var p = probs[k] / count[k] * d.SubDistributionPortion;
            var q = Math.Pow(2.0, Math.Floor(Math.Log2(size)));
            var step = Math.Max(Math.Min(q, .5), q / 2);
            var dd = 1000 / step * (1000 / step);
            var x = (float)Math.Max(0, a.AggregateSize);
            var e = (float)Math.Min(1, a.AggregateSizeMax);
            var r = 0.0;
            while (x < e)
            {
                r += Influence(x, a.AggregateSize, a.AggregateSizeMax) * hist[(int)(x * 10f)];
                x += .1f;
            }
            total += p * dd * r;
        }
        return total;
    }

    /// <summary><c>infl</c> : poids de l'affleurement x pour un modèle d'affleurement [a, b] (racine du produit de deux lissages).</summary>
    private static double Influence(double x, double a, double b)
    {
        var m = (a + b) / 2;
        var v = m != a ? Smooth((x - a) / (m - a)) * Smooth((x - b) / (m - b)) : 0;
        return v > 0 ? Math.Pow(v, .5) : 0;
    }

    private static double Smooth(double t)
    {
        t = Math.Min(Math.Max(t, 0.0), 1.0);
        return t * t * (3 - 2 * t);
    }
}
