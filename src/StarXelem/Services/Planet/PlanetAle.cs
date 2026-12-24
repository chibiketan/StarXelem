using System.Globalization;
using System.Text.Json;

namespace StarXelem.Services.Planet;

/// <summary>Ce qui décide où une distribution de ressource peut apparaître (<c>eDistType</c>).</summary>
public enum PlanetDistributionKind
{
    Unknown,

    /// <summary><c>eGeology</c> : une géologie.</summary>
    Geology,

    /// <summary><c>eSubstate</c> : un sol.</summary>
    Soil,

    /// <summary><c>eTagSet</c> : des étiquettes de végétation ou de biome (<see cref="PlanetBiomeTag"/>).</summary>
    TagSet,
}

/// <summary>Une distribution de ressource de la planète (bloc <c>distributions</c> d'un <c>resourceDistributions</c>).</summary>
/// <param name="DistGuid">GUID de la géologie ou du sol visé (voir <see cref="PlanetAle.GeologySetGuids"/>, <see cref="PlanetAle.SoilSetGuids"/>).</param>
/// <param name="Density">Densité, en amas par km² (<c>fDensity</c>).</param>
/// <param name="SubDistributionPortion">Part des 64 sous-zones retenues (<c>fSubDistributionPortion</c>).</param>
public sealed record PlanetDistribution(
    string Guid,
    string DistGuid,
    PlanetDistributionKind Kind,
    double Density,
    string Name,
    int BiomeMask,
    double SubDistributionPortion,
    double AssetSizeMin,
    double AssetSizeMax,
    string? EntityClass);

/// <summary>Une ressource de la planète et ses distributions.</summary>
/// <param name="Index">Rang dans <c>resourceDistributions</c> : il entre dans les hachages du tirage.</param>
/// <param name="PlanetResourceGuid">GUID du fichier <c>.resource</c>.</param>
public sealed record PlanetResourceDistribution(int Index, string Guid, string PlanetResourceGuid, IReadOnlyList<PlanetDistribution> Distributions);

/// <summary>
/// Contenu utile d'un fichier <c>&lt;planète&gt;.ale</c> (dans le <c>.socpak</c> de la planète) : un en-tête binaire suivi d'un JSON.
/// </summary>
public sealed class PlanetAle
{
    /// <summary>Version du format (<c>version</c>).</summary>
    public int Version { get; init; }

    /// <summary>Rayon du terrain, en mètres (<c>tSphere.fPlanetTerrainRadius</c>).</summary>
    public double TerrainRadius { get; init; }

    /// <summary>Amplitude de la carte d'altitude globale, en mètres (<c>tSphere.fScaleH</c>).</summary>
    public double ScaleH { get; init; }

    /// <summary>Pas des textures d'écosystème, en texels de la carte globale (<c>tSphere.fFractalScale</c>).</summary>
    public double FractalScale { get; init; }

    /// <summary>Durée d'un tour de la planète, en heures (<c>fRotationSpeed</c>).</summary>
    public double RotationHours { get; init; }

    /// <summary>GUID des écosystèmes, dans l'ordre des index de <see cref="EcoIndex"/>.</summary>
    public IReadOnlyList<string> EcoSystemGuids { get; init; } = [];

    /// <summary>GUID des géologies, dans l'ordre des identifiants de la carte <c>_geo_soil_type</c>.</summary>
    public IReadOnlyList<string> GeologySetGuids { get; init; } = [];

    /// <summary>GUID des sols, dans l'ordre des identifiants de la carte <c>_geo_soil_type</c>.</summary>
    public IReadOnlyList<string> SoilSetGuids { get; init; } = [];

    /// <summary>Jeu de textures de chaque sol (<c>soilIDToSoilTexSetIndex</c>).</summary>
    public IReadOnlyList<int> SoilIdToSoilTexSetIndex { get; init; } = [];

    /// <summary>Ressources et leurs distributions, dans l'ordre du fichier.</summary>
    public IReadOnlyList<PlanetResourceDistribution> ResourceDistributions { get; init; } = [];

    /// <summary>Largeur des cartes <c>splatMap</c> et <c>randomOffset</c>.</summary>
    public int SplatWidth { get; init; }

    /// <summary>Hauteur des cartes <c>splatMap</c> et <c>randomOffset</c>.</summary>
    public int SplatHeight { get; init; }

    /// <summary>Écosystème de chaque pixel : 4 bits hauts du canal 2 de <c>splatMap</c> (<c>[y * largeur + x]</c>).</summary>
    public byte[] EcoIndex { get; init; } = [];

    /// <summary>Décalage des textures de chaque pixel (<c>randomOffset</c>) : 4 bits bas en x, 4 bits hauts en y, en seizièmes.</summary>
    public byte[] RandomOffset { get; init; } = [];

    /// <summary>
    /// Lit un fichier <c>.ale</c> : saute l'en-tête binaire jusqu'au premier <c>{</c>, puis lit le JSON en flux
    /// (les cartes <c>splatMap</c> et <c>randomOffset</c> comptent 42 millions de nombres).
    /// </summary>
    public static PlanetAle Read(byte[] bytes)
    {
        var start = Array.IndexOf(bytes, (byte)'{');
        if (start < 0)
        {
            throw new InvalidDataException("Fichier .ale sans JSON.");
        }

        var reader = new Utf8JsonReader(bytes.AsSpan(start), new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var version = 0;
        JsonDocument? general = null;
        byte[]? splat = null;
        byte[]? offsets = null;
        int[] splatXy = [0, 0];

        Expect(ref reader, JsonTokenType.StartObject);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            reader.Read();
            if (name == "version" && reader.TokenType == JsonTokenType.Number)
            {
                version = reader.GetInt32();
            }
            else if (name == "data" && reader.TokenType == JsonTokenType.StartObject)
            {
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var key = reader.GetString();
                    reader.Read();
                    switch (key)
                    {
                        case "General":
                            general = JsonDocument.ParseValue(ref reader);
                            break;
                        case "globalSplatXY":
                            splatXy = ReadInts(ref reader);
                            break;
                        case "splatMap":
                            splat = ReadChannel(ref reader, channels: 4, channel: 2, shift: 4);
                            break;
                        case "randomOffset":
                            offsets = ReadChannel(ref reader, channels: 1, channel: 0, shift: 0);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }
            }
            else
            {
                reader.Skip();
            }
        }

        if (general is null || splat is null || offsets is null)
        {
            throw new InvalidDataException("Fichier .ale incomplet : General, splatMap ou randomOffset absent.");
        }

        using (general)
        {
            var g = general.RootElement;
            var sphere = g.GetProperty("tSphere");
            var resources = new List<PlanetResourceDistribution>();
            var index = 0;
            foreach (var r in g.GetProperty("resourceDistributions").EnumerateArray())
            {
                var dists = new List<PlanetDistribution>();
                foreach (var d in r.GetProperty("distributions").EnumerateArray())
                {
                    var size = d.TryGetProperty("assetSizeRange", out var s) ? s.EnumerateArray().Select(x => x.GetDouble()).ToArray() : [0, 0];
                    dists.Add(new PlanetDistribution(
                        Str(d, "guid") ?? "",
                        Str(d, "distGUID") ?? "",
                        ParseKind(Str(d, "eDistType")),
                        Num(d, "fDensity"),
                        Str(d, "name") ?? "",
                        (int)Num(d, "biomeMask"),
                        Num(d, "fSubDistributionPortion"),
                        size.ElementAtOrDefault(0),
                        size.ElementAtOrDefault(1),
                        Str(d, "entityClass")));
                }
                resources.Add(new PlanetResourceDistribution(index++, Str(r, "guid") ?? "", Str(r, "planetResourceGUID") ?? "", dists));
            }

            return new PlanetAle
            {
                Version = version,
                TerrainRadius = Num(sphere, "fPlanetTerrainRadius"),
                ScaleH = Num(sphere, "fScaleH"),
                FractalScale = Num(sphere, "fFractalScale"),
                RotationHours = Num(g, "fRotationSpeed"),
                EcoSystemGuids = Strings(g, "uniqueEcoSystemsGUIDs"),
                GeologySetGuids = Strings(g, "uniqueGeologySetGUIDs"),
                SoilSetGuids = Strings(g, "uniqueSoilSetGUIDs"),
                SoilIdToSoilTexSetIndex = g.TryGetProperty("soilIDToSoilTexSetIndex", out var st) ? st.EnumerateArray().Select(x => x.GetInt32()).ToArray() : [],
                ResourceDistributions = resources,
                SplatWidth = splatXy[0],
                SplatHeight = splatXy[1],
                EcoIndex = splat,
                RandomOffset = offsets,
            };
        }
    }

    internal static PlanetDistributionKind ParseKind(string? distType) => distType switch
    {
        "eGeology" => PlanetDistributionKind.Geology,
        "eSubstate" => PlanetDistributionKind.Soil,
        "eTagSet" => PlanetDistributionKind.TagSet,
        _ => PlanetDistributionKind.Unknown,
    };

    private static void Expect(ref Utf8JsonReader reader, JsonTokenType type)
    {
        if (!reader.Read() || reader.TokenType != type)
        {
            throw new InvalidDataException($"JSON .ale inattendu : {type} attendu, {reader.TokenType} lu.");
        }
    }

    private static int[] ReadInts(ref Utf8JsonReader reader)
    {
        var list = new List<int>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            list.Add(reader.GetInt32());
        }
        return list.ToArray();
    }

    /// <summary>Lit un tableau d'octets entrelacés et garde un canal, décalé de <paramref name="shift"/> bits.</summary>
    private static byte[] ReadChannel(ref Utf8JsonReader reader, int channels, int channel, int shift)
    {
        var result = new List<byte>(1 << 23);
        var i = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (i % channels == channel)
            {
                result.Add((byte)(reader.GetInt32() >> shift));
            }
            i++;
        }
        return result.ToArray();
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.Parse(v.GetString() ?? "0", CultureInfo.InvariantCulture)
            : 0;

    private static string[] Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [];
}
