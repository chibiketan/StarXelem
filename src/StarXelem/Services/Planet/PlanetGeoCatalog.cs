using System.Text.Json;

namespace StarXelem.Services.Planet;

/// <summary>Ressource de planète (fichier <c>.resource</c>).</summary>
public sealed record PlanetResource(string Guid, string Name, bool Minable);

/// <summary>Jeu de géologie (fichier <c>.geology</c>) : modèles de rochers dispersés et probabilité de chaque classe de taille.</summary>
/// <param name="Name">Nom du fichier sans extension (ex. <c>granite_01</c>).</param>
/// <param name="ScatteredAssets">GUID des <c>.geoasset</c> dispersés.</param>
/// <param name="SizeProbabilities">Probabilité de chaque classe de taille (8 classes).</param>
/// <param name="SizeNumberOfAssets">Nombre de modèles retenus par classe de taille.</param>
public sealed record PlanetGeologySet(
    string Guid,
    string Name,
    IReadOnlyList<string> ScatteredAssets,
    IReadOnlyList<double> SizeProbabilities,
    IReadOnlyList<int> SizeNumberOfAssets);

/// <summary>Modèle de rocher (fichier <c>.geoasset</c>).</summary>
/// <param name="Path">Chemin du fichier dans le p4k (normalisé).</param>
/// <param name="Size">Taille du modèle, en mètres (<c>size[0]</c>).</param>
/// <param name="RandomScaleMin">Échelle minimale d'un rocher (<c>vRandomScale</c>).</param>
/// <param name="RandomScaleMax">Échelle maximale.</param>
/// <param name="BedrockScaleRatio">Part du tirage au hasard dans l'échelle, le reste venant de l'affleurement (<c>fBedrockScaleRatio</c>).</param>
/// <param name="BedrockPointOfMaxInfluence">Affleurement, au-dessus du minimum, qui donne l'échelle la plus grande (<c>fBedrockPointOfMaxInfluence</c>).</param>
/// <param name="AggregateSize">Affleurement minimal (<c>fAggregateSize</c>).</param>
/// <param name="AggregateSizeMax">Affleurement maximal (<c>fAggregateSizeMax</c>).</param>
/// <param name="MaxSoilDepth">Épaisseur de sol maximale, en mètres (<c>fMaxSoilDepth</c>).</param>
/// <param name="IsMineable">Rocher minable (<c>ePromotionType</c> = <c>eMineable</c>).</param>
/// <param name="GeomPath">Chemin de la géométrie (<c>.cgf</c>).</param>
/// <param name="MineableCfgPath">Modèle minable (<c>Mineable_cfg_path</c>), vide si le rocher ne se mine pas.</param>
/// <param name="GroundCover">Couvre-sol (<c>bGroundCover</c>) : ignoré dans le décompte des modèles par classe de taille.</param>
public sealed record PlanetGeoAsset(
    string Guid,
    string Path,
    double Size,
    double SlopeMinDeg,
    double SlopeMaxDeg,
    double RandomScaleMin,
    double RandomScaleMax,
    double BedrockScaleRatio,
    double BedrockPointOfMaxInfluence,
    double AggregateSize,
    double AggregateSizeMax,
    double MaxSoilDepth,
    bool IsMineable,
    string GeomPath,
    string MineableCfgPath,
    bool GroundCover)
{
    /// <summary>Nom du fichier sans extension (ex. <c>rock_02_bld_a_0730</c>).</summary>
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>Sous-zones d'une distribution de ressource : la ressource apparaît là où la sous-zone de la géologie (ou du sol) est entre <see cref="Start"/> et <see cref="End"/>.</summary>
/// <param name="ResourceIndex">Rang de la ressource dans <c>resourceDistributions</c>.</param>
/// <param name="ResourceName">Nom de la ressource (fichier <c>.resource</c>), ou son GUID s'il est inconnu.</param>
/// <param name="ZoneId">Identifiant de la géologie (0 à 3) ou du sol (index dans <c>uniqueSoilSetGUIDs</c>).</param>
public sealed record PlanetResourceZone(
    int ResourceIndex,
    string ResourceName,
    PlanetDistribution Distribution,
    bool IsGeology,
    int ZoneId,
    int Start,
    int End);

/// <summary>Catalogue des géologies, des modèles de rochers et des ressources des planètes, lu dans le p4k.</summary>
public sealed class PlanetGeoCatalog
{
    public required IReadOnlyDictionary<string, PlanetResource> Resources { get; init; }

    public required IReadOnlyDictionary<string, PlanetGeologySet> Geologies { get; init; }

    public required IReadOnlyDictionary<string, PlanetGeoAsset> Assets { get; init; }

    /// <summary>Lit tous les <c>.resource</c>, <c>.geology</c> et <c>.geoasset</c> de <c>Data/Libs/Planets</c>.</summary>
    public static PlanetGeoCatalog Load(PlanetFileSource source)
    {
        var resources = new Dictionary<string, PlanetResource>(StringComparer.OrdinalIgnoreCase);
        var geologies = new Dictionary<string, PlanetGeologySet>(StringComparer.OrdinalIgnoreCase);
        var assets = new Dictionary<string, PlanetGeoAsset>(StringComparer.OrdinalIgnoreCase);
        var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

        foreach (var path in source.Paths.Where(p => p.StartsWith("data/libs/planets/", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var ext = System.IO.Path.GetExtension(path);
            if (ext is not (".resource" or ".geology" or ".geoasset"))
            {
                continue;
            }
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(source.Read(path), options);
            }
            catch (JsonException)
            {
                continue;
            }
            using (doc)
            {
                var r = doc.RootElement;
                switch (ext)
                {
                    case ".resource":
                        var rg = Str(r, "guid");
                        if (rg is not null)
                        {
                            resources.TryAdd(rg, new PlanetResource(rg, Str(r, "name") ?? System.IO.Path.GetFileNameWithoutExtension(path),
                                r.TryGetProperty("bMinable", out var m) && m.ValueKind == JsonValueKind.True));
                        }
                        break;
                    case ".geology":
                        var gg = Str(r, "GUID");
                        if (gg is not null)
                        {
                            geologies.TryAdd(gg, new PlanetGeologySet(gg, System.IO.Path.GetFileNameWithoutExtension(path),
                                Arr(r, "scatteredAssets").Select(x => x.GetString() ?? "").ToArray(),
                                Arr(r, "sizeProbabilities").Select(x => x.GetDouble()).ToArray(),
                                Arr(r, "sizeNumberOfAssets").Select(x => x.GetInt32()).ToArray()));
                        }
                        break;
                    default:
                        var ag = Str(r, "GUID");
                        if (ag is not null)
                        {
                            var size = Arr(r, "size").Select(x => x.GetDouble()).ToArray();
                            var slope = Arr(r, "vSlopeRangeDeg").Select(x => x.GetDouble()).ToArray();
                            var scale = Arr(r, "vRandomScale").Select(x => x.GetDouble()).ToArray();
                            assets.TryAdd(ag, new PlanetGeoAsset(ag, path, size.ElementAtOrDefault(0), slope.ElementAtOrDefault(0), slope.ElementAtOrDefault(1),
                                scale.ElementAtOrDefault(0), scale.ElementAtOrDefault(1), Num(r, "fBedrockScaleRatio"), Num(r, "fBedrockPointOfMaxInfluence"),
                                Num(r, "fAggregateSize"), Num(r, "fAggregateSizeMax"),
                                Num(r, "fMaxSoilDepth"), Str(r, "ePromotionType") == "eMineable", Str(r, "geomPath") ?? "", Str(r, "Mineable_cfg_path") ?? "",
                                r.TryGetProperty("bGroundCover", out var gc) && gc.ValueKind == JsonValueKind.True));
                        }
                        break;
                }
            }
        }

        return new PlanetGeoCatalog { Resources = resources, Geologies = geologies, Assets = assets };
    }

    /// <summary>
    /// Sous-zones de chaque distribution par géologie ou par sol (celles à étiquettes sont ignorées) : <c>W = int(portion × 64)</c>,
    /// début = <c>((id × 27 + rang) × 19) mod max(1, 64 − W)</c>, fin = début + W.
    /// </summary>
    public IReadOnlyList<PlanetResourceZone> ResourceZones(PlanetAle ale)
    {
        var result = new List<PlanetResourceZone>();
        foreach (var r in ale.ResourceDistributions)
        {
            var name = Resources.TryGetValue(r.PlanetResourceGuid, out var res) ? res.Name : r.PlanetResourceGuid;
            foreach (var d in r.Distributions)
            {
                var isGeo = d.Kind == PlanetDistributionKind.Geology;
                if (!isGeo && d.Kind != PlanetDistributionKind.Soil)
                {
                    continue;
                }
                var ids = isGeo ? ale.GeologySetGuids : ale.SoilSetGuids;
                var k = -1;
                for (var i = 0; i < ids.Count && k < 0; i++)
                {
                    if (string.Equals(ids[i], d.DistGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        k = i;
                    }
                }
                if (k < 0)
                {
                    continue;
                }
                var w = (int)(d.SubDistributionPortion * 64);
                var n = Math.Max(1, 64 - w);
                var start = (k * 27 + r.Index) * 19 % n;
                result.Add(new PlanetResourceZone(r.Index, name, d, isGeo, k, start, start + w));
            }
        }
        return result;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static IEnumerable<JsonElement> Arr(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
}
