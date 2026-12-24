using System.Text.Json;

namespace StarXelem.Services.Planet;

/// <summary>Planète V5 à calculer : système et nom des fichiers (ex. <c>nyx</c>, <c>nyx1</c>).</summary>
public sealed record PlanetId(string System, string Planet)
{
    public static readonly PlanetId Nyx1 = new("nyx", "nyx1");

    /// <summary>Conteneur d'objets de la planète.</summary>
    public string SocpakPath => $"data/objectcontainers/pu/system/{System}/{Planet}.socpak";

    /// <summary>Dossier des textures globales.</summary>
    public string GlobalTexturePrefix => $"data/textures/planets/global/{System}/{Planet}/{Planet}";
}

/// <summary>
/// Données de terrain d'une planète V5, lues dans le p4k : cartes globales, textures des écosystèmes, couche intermédiaire et relief de la roche.
/// Les tableaux sont rangés ligne par ligne (<c>[y * largeur + x]</c>).
/// </summary>
/// <remarks>Portage de <c>terrain.py</c>, <c>zones.py</c>, <c>savrilium.py</c> (couche intermédiaire) et <c>roche.py</c> (relief).</remarks>
public sealed class PlanetTerrainData
{
    /// <summary>Largeur des cartes globales d'altitude et d'écosystèmes (4096).</summary>
    public const int GlobalWidth = 4096;

    /// <summary>Hauteur des cartes globales d'altitude et d'écosystèmes (2048).</summary>
    public const int GlobalHeight = 2048;

    /// <summary>Largeur des cartes de sol et de géologie (2048).</summary>
    public const int ZoneWidth = 2048;

    /// <summary>Hauteur des cartes de sol et de géologie (1024).</summary>
    public const int ZoneHeight = 1024;

    public required PlanetAle Ale { get; init; }

    /// <summary>Texture de données des écosystèmes, sans extension, dans l'ordre des index (ex. <c>flatland_tundra_01/flatland_tundra_01_data</c>).</summary>
    public required IReadOnlyList<string> EcoNames { get; init; }

    /// <summary>Côté des textures <see cref="EcoAggregate"/> et <see cref="EcoSoil"/> (1024).</summary>
    public required int EcoDataSize { get; init; }

    /// <summary>Taille d'affleurement de la roche, par écosystème (premier canal des <c>_data.dds</c>, octet tronqué).</summary>
    public required byte[][] EcoAggregate { get; init; }

    /// <summary>
    /// Histogramme en 10 cases de l'affleurement, par écosystème : part des texels dont <c>int(valeur / 256 × 10)</c> vaut la case,
    /// calculée en simple précision sur la texture entière (comme <c>rmip.py</c> et le jeu, pour le seuil du tirage).
    /// </summary>
    public required double[][] EcoAggregateHistogram { get; init; }

    /// <summary>Sol local, par écosystème (second canal des <c>_data.dds</c>, octet tronqué).</summary>
    public required byte[][] EcoSoil { get; init; }

    /// <summary>Côté des textures <see cref="EcoElevation"/> (2048).</summary>
    public required int EcoElevationSize { get; init; }

    /// <summary>Altitude locale, par écosystème (<c>_elev.dds</c>, 16 bits, ±1 000 m).</summary>
    public required ushort[][] EcoElevation { get; init; }

    /// <summary>Altitude globale (<c>_elev.dds</c>, 4096 × 2048, 16 bits, amplitude <see cref="PlanetAle.ScaleH"/>).</summary>
    public required ushort[] GlobalElevation { get; init; }

    /// <summary>Quantité de sol globale (<c>_soil_amount.dds</c>, 2048 × 1024, premier canal, octet tronqué).</summary>
    public required byte[] SoilAmount { get; init; }

    /// <summary>Géologie (0 à 3) : 2 bits hauts de l'octet 2 de <c>_geo_soil_type.dds</c>.</summary>
    public required byte[] Geology { get; init; }

    /// <summary>Sous-zone de la géologie (0 à 63) : 6 bits bas de l'octet 2.</summary>
    public required byte[] GeologySubZone { get; init; }

    /// <summary>Sol (1 à 4) : 2 bits hauts de l'octet 1, plus 1.</summary>
    public required byte[] Soil { get; init; }

    /// <summary>Sous-zone du sol (0 à 63) : 6 bits bas de l'octet 1.</summary>
    public required byte[] SoilSubZone { get; init; }

    /// <summary>
    /// Pluie annuelle suffisante pour l'herbe (4096 × 2048) : premier canal de <c>_hum_temp.dds</c>, de 0 à <see cref="MaxAnnualRainfall"/> mm,
    /// au moins <see cref="GrassMinAnnualRainfall"/>.
    /// </summary>
    public required bool[] GrassRainfall { get; init; }

    /// <summary>Pluie annuelle minimale de l'herbe <c>grass_01</c>, en mm (<c>minAnnualRainfall</c> de son <c>.climasset</c>).</summary>
    public const float GrassMinAnnualRainfall = 400;

    /// <summary>
    /// Pluie annuelle représentée par la valeur 255 de la carte, en mm. Échelle supposée : elle n'a pas été lue dans l'exe. Deux relevés en jeu la
    /// soutiennent (2026-12-24) : 170 mm, presque pas d'herbe ; 1 040 mm, herbe dense.
    /// </summary>
    public const float MaxAnnualRainfall = 2500;

    /// <summary>Terres émergées (2048 × 1024), voir <see cref="PlanetTerrainLoader.ComputeLand"/>.</summary>
    public bool[] Land { get; set; } = [];

    /// <summary>Couche intermédiaire : huit textures <c>soil_01_*</c> (second canal, 1024²), dans l'ordre de <see cref="PlanetTerrainLoader.MediumLayerNames"/>.</summary>
    public required float[][] MediumLayers { get; init; }

    /// <summary>Relief de la roche, côtés (<c>rock_02_side_02_displ</c>, 2048², de 0 à 1).</summary>
    public required float[] RockSide { get; init; }

    /// <summary>Relief de la roche, dessus (<c>rock_02_top_01_displ</c>, 2048², de 0 à 1).</summary>
    public required float[] RockTop { get; init; }
}

/// <summary>Lit les données de terrain d'une planète V5 dans le p4k.</summary>
public static class PlanetTerrainLoader
{
    /// <summary>Taille de l'en-tête d'un <c>.dds</c> sans extension DX10.</summary>
    private const int DdsHeader = 128;

    /// <summary>Textures de la couche intermédiaire, dans l'ordre des index utilisés par le tirage des tuiles.</summary>
    public static readonly string[] MediumLayerNames = ["flat_01", "flat_02", "flat_03", "flat_04", "mid_01", "mid_02", "steep_01", "steep_02"];

    /// <summary>Lit le <c>.ale</c> de la planète dans son <c>.socpak</c>.</summary>
    public static PlanetAle ReadAle(PlanetFileSource source, PlanetId planet)
    {
        var aleName = planet.Planet + ".ale";
        var files = source.ReadSocpak(planet.SocpakPath, n => n == aleName || n.EndsWith("/" + aleName, StringComparison.Ordinal));
        if (files.Count == 0)
        {
            throw new FileNotFoundException($"{aleName} absent de {planet.SocpakPath}");
        }
        return PlanetAle.Read(files.Values.First());
    }

    /// <summary>Lit toutes les données de terrain. <see cref="PlanetTerrainData.Land"/> reste vide : voir <see cref="ComputeLand"/>.</summary>
    public static PlanetTerrainData Load(PlanetFileSource source, PlanetId planet, PlanetAle ale)
    {
        var ecoNames = ResolveEcoSystems(source, ale);
        var agg = new byte[ecoNames.Count][];
        var aggHist = new double[ecoNames.Count][];
        var soil = new byte[ecoNames.Count][];
        var elev = new ushort[ecoNames.Count][];
        var elevSize = 0;
        for (var i = 0; i < ecoNames.Count; i++)
        {
            // comme terrain.py : texture « dossier/nom_data », altitude « nom_elev.dds »
            var n = ecoNames[i];
            var stem = n.Split('/')[^1].Replace("_data", "", StringComparison.Ordinal);
            var data = source.Read(Find(source, $"/{n}.dds.6", "data/textures/planets/terrain/"));
            var aggF = Bc4Decoder.Decode(data, 1024, 1024, 16, 0);
            agg[i] = new byte[aggF.Length];
            var counts = new long[10];
            for (var k = 0; k < aggF.Length; k++)
            {
                agg[i][k] = (byte)aggF[k];
                counts[(int)(aggF[k] / 256f * 10f)]++;
            }
            aggHist[i] = counts.Select(c => (double)c / aggF.Length).ToArray();
            soil[i] = Bc4Decoder.DecodeBytes(data, 1024, 1024, 16, 8);
            elev[i] = ReadUInt16(source.Read(Find(source, $"/{stem}_elev.dds", "data/textures/planets/terrain/")), DdsHeader);
            var side = (int)Math.Round(Math.Sqrt(elev[i].Length));
            if (side * side != elev[i].Length || (elevSize != 0 && side != elevSize))
            {
                throw new InvalidDataException($"Altitude de l'écosystème {n} : taille inattendue ({elev[i].Length} valeurs).");
            }
            elevSize = side;
        }

        var p = planet.GlobalTexturePrefix;
        var globalElev = ReadUInt16(source.Read(p + "_elev.dds"), DdsHeader);
        var soilAmount = Bc4Decoder.DecodeBytes(source.Read(p + "_soil_amount.dds.6"), PlanetTerrainData.ZoneWidth, PlanetTerrainData.ZoneHeight, 16, 0);
        var grass = Bc4Decoder.Decode(source.Read(p + "_hum_temp.dds.7"), PlanetTerrainData.GlobalWidth, PlanetTerrainData.GlobalHeight, 16, 0)
            .Select(x => x / 255f * PlanetTerrainData.MaxAnnualRainfall >= PlanetTerrainData.GrassMinAnnualRainfall).ToArray();
        var raw = source.Read(p + "_geo_soil_type.dds");
        var n2 = PlanetTerrainData.ZoneWidth * PlanetTerrainData.ZoneHeight;
        var geo = new byte[n2];
        var gs = new byte[n2];
        var so = new byte[n2];
        var ss = new byte[n2];
        for (var i = 0; i < n2; i++)
        {
            var b1 = raw[DdsHeader + 4 * i + 1];
            var b2 = raw[DdsHeader + 4 * i + 2];
            geo[i] = (byte)(b2 >> 6);
            gs[i] = (byte)(b2 & 63);
            so[i] = (byte)((b1 >> 6) + 1);
            ss[i] = (byte)(b1 & 63);
        }

        var med = MediumLayerNames.Select(n => Bc4Decoder.Decode(source.Read(Find(source, $"/soil_01_{n}_data.dds.6", "data/textures/planets/surface/medium/")), 1024, 1024, 16, 8))
            .ToArray();
        float[] Rock(string name)
        {
            var f = Bc4Decoder.Decode(source.Read(Find(source, $"/{name}.dds.7", "data/textures/planets/surface/bedrock/")), 2048, 2048, 8, 0);
            for (var i = 0; i < f.Length; i++)
            {
                f[i] /= 255f;
            }
            return f;
        }

        return new PlanetTerrainData
        {
            Ale = ale,
            EcoNames = ecoNames,
            EcoDataSize = 1024,
            EcoAggregate = agg,
            EcoAggregateHistogram = aggHist,
            EcoSoil = soil,
            EcoElevationSize = elevSize,
            EcoElevation = elev,
            GlobalElevation = globalElev,
            SoilAmount = soilAmount,
            GrassRainfall = grass,
            Geology = geo,
            GeologySubZone = gs,
            Soil = so,
            SoilSubZone = ss,
            MediumLayers = med,
            RockSide = Rock("rock_02_side_02_displ"),
            RockTop = Rock("rock_02_top_01_displ"),
        };
    }

    /// <summary>
    /// Associe chaque GUID d'écosystème du <c>.ale</c> à son nom de texture, d'après les fichiers <c>.eco</c>
    /// (<c>Textures.ecoSystemDataTexture</c> = <c>nom/nom_data.tif</c>).
    /// </summary>
    public static IReadOnlyList<string> ResolveEcoSystems(PlanetFileSource source, PlanetAle ale)
    {
        var byGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in source.Paths.Where(p => p.EndsWith(".eco", StringComparison.Ordinal)))
        {
            try
            {
                using var doc = JsonDocument.Parse(source.Read(path), new JsonDocumentOptions { AllowTrailingCommas = true });
                var root = doc.RootElement;
                if (root.TryGetProperty("GUID", out var g) && root.TryGetProperty("Textures", out var t)
                    && t.TryGetProperty("ecoSystemDataTexture", out var d) && d.GetString() is { } tex)
                {
                    var rel = PlanetFileSource.Normalize(tex);
                    byGuid.TryAdd(g.GetString() ?? "", rel[..rel.LastIndexOf('.')]);
                }
            }
            catch (JsonException)
            {
                // fichier .eco d'un autre format : ignoré
            }
        }

        return ale.EcoSystemGuids.Select(g => byGuid.TryGetValue(g, out var n)
            ? n
            : throw new InvalidDataException($"Écosystème {g} introuvable dans les fichiers .eco")).ToArray();
    }

    /// <summary>
    /// Terres émergées sur la grille 2048 × 1024 : moyenne de l'altitude <c>a·E + b</c> sur chaque carré de 2 × 2 pixels de la carte
    /// d'altitude globale, puis altitude &gt; 0.
    /// </summary>
    /// <remarks>
    /// Le script Python ajuste <c>a</c> et <c>b</c> sur l'altitude des lieux (<see cref="FitLandFromPlaces"/>) ; la valeur théorique est
    /// <c>a = fScaleH / 65535</c>, <c>b = −fScaleH / 2</c>.
    /// </remarks>
    public static bool[] ComputeLand(PlanetTerrainData data, double a, double b)
    {
        var w = PlanetTerrainData.ZoneWidth;
        var h = PlanetTerrainData.ZoneHeight;
        var e = data.GlobalElevation;
        var land = new bool[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var r0 = 2 * y * PlanetTerrainData.GlobalWidth + 2 * x;
                var r1 = r0 + PlanetTerrainData.GlobalWidth;
                // même ordre de sommation que numpy (mean sur les axes 1 puis 3) : les écarts d'arrondi sont sans effet sur le signe
                var s = (a * e[r0] + b + (a * e[r1] + b)) + (a * e[r0 + 1] + b + (a * e[r1 + 1] + b));
                land[y * w + x] = s / 4 > 0;
            }
        }
        return land;
    }

    /// <summary>
    /// Ajuste <c>altitude = a·E + b</c> par moindres carrés sur les lieux à plus de 50 m d'altitude (comme <c>zones.py</c>).
    /// </summary>
    /// <param name="places">Positions des lieux dans le repère de la planète, en mètres.</param>
    public static (double A, double B) FitLandFromPlaces(PlanetTerrainData data, IEnumerable<(double X, double Y, double Z)> places, double radius)
    {
        double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
        foreach (var (x, y, z) in places)
        {
            var r = Math.Sqrt(x * x + y * y + z * z);
            var alt = r - radius;
            if (alt <= 50)
            {
                continue;
            }
            var (u, v) = PlanetTerrain.GameUv(new UnitVector(x / r, y / r, z / r));
            var py = Math.Clamp((int)(v * PlanetTerrainData.GlobalHeight), 0, PlanetTerrainData.GlobalHeight - 1);
            var px = (int)(u * PlanetTerrainData.GlobalWidth) % PlanetTerrainData.GlobalWidth;
            double e = data.GlobalElevation[py * PlanetTerrainData.GlobalWidth + px];
            n++;
            sx += e;
            sy += alt;
            sxx += e * e;
            sxy += e * alt;
        }
        var a = (n * sxy - sx * sy) / (n * sxx - sx * sx);
        return (a, (sy - a * sx) / n);
    }

    private static string Find(PlanetFileSource source, string suffix, string under) =>
        source.FindBySuffix(suffix, under) ?? throw new FileNotFoundException($"Texture introuvable : *{suffix} sous {under}");

    private static ushort[] ReadUInt16(byte[] bytes, int offset)
    {
        var n = (bytes.Length - offset) / 2;
        var r = new ushort[n];
        Buffer.BlockCopy(bytes, offset, r, 0, n * 2);
        return r;
    }
}
