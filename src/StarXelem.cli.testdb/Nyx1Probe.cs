using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using StarBreaker.Common;
using StarBreaker.DataCoreGenerated;
using StarXelem.Services;
using StarXelem.Services.Planet;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// <c>--probe-nyx1 [--ref=dossier]</c> : lit les données de terrain et les lieux de Nyx I dans le p4k, affiche les comptes et,
/// avec <c>--ref</c>, compare chaque valeur à l'échantillon de référence produit par les scripts Python
/// (<c>nyx1-ref-terrain.csv</c>, <c>nyx1-ref-lieux.csv</c>, <c>nyx1-ref-hubs.csv</c>, <c>nyx1-ref-stats.json</c>).
/// </summary>
internal static class Nyx1Probe
{
    public static async Task<int> RunAsync(IP4kService p4kService, string[] args)
    {
        var sw = Stopwatch.StartNew();
        var source = new PlanetFileSource(p4kService.RawP4kFile);
        Console.WriteLine($"Index des fichiers de planète : {source.Paths.Count()} entrées ({sw.Elapsed.TotalSeconds:F1} s)");

        var planet = PlanetId.Nyx1;
        var ale = PlanetTerrainLoader.ReadAle(source, planet);
        Console.WriteLine($".ale : version {ale.Version}, R = {ale.TerrainRadius}, fScaleH = {ale.ScaleH}, fFractalScale = {ale.FractalScale}, " +
                          $"rotation {ale.RotationHours} h, {ale.EcoSystemGuids.Count} écosystèmes, {ale.GeologySetGuids.Count} géologies, " +
                          $"{ale.SoilSetGuids.Count} sols, {ale.ResourceDistributions.Count} ressources, splat {ale.SplatWidth}×{ale.SplatHeight} " +
                          $"({sw.Elapsed.TotalSeconds:F1} s)");

        var data = PlanetTerrainLoader.Load(source, planet, ale);
        Console.WriteLine($"Textures : {string.Join(", ", data.EcoNames.Select(n => n.Split('/')[^1]))} ({sw.Elapsed.TotalSeconds:F1} s)");

        if (args.Contains("--list-socpak"))
        {
            var names = new List<string>();
            source.ReadSocpak(planet.SocpakPath, n =>
            {
                names.Add(n);
                return false;
            });
            Console.WriteLine($"{planet.SocpakPath} : {names.Count} entrées");
            foreach (var g in names.GroupBy(n => string.Join('/', n.Split('/').Take(2))).OrderByDescending(g => g.Count()).Take(15))
            {
                Console.WriteLine($"  {g.Count(),6} {g.Key} (ex. {g.First()})");
            }
        }

        var raw = PlanetPoiReader.Read(source, planet, ale.TerrainRadius);
        var guids = raw.Select(p => p.StarMapRecordGuid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var presets = new Dictionary<string, PlanetStarMapPreset?>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in guids)
        {
            var r = await p4kService.GetRecordWithSpecificDepth(new CigGuid(g), 1).ConfigureAwait(false);
            var name = r is null ? "?" : r.RecordName[(r.RecordName.IndexOf('.') + 1)..];
            presets[g] = r?.Data switch
            {
                StarMapPreset sp => new PlanetStarMapPreset(name, sp.visibilitySettings?.hideInStarmap ?? true),
                StarMapObject so => new PlanetStarMapPreset(name, so.hideInStarmap),
                _ => null,
            };
            Console.WriteLine($"  enregistrement de carte {g} : {r?.RecordName ?? "introuvable"} ({r?.Data?.GetType().Name}), " +
                              $"hideInStarmap = {presets[g]?.HideInStarmap}");
        }
        var pois = PlanetPoiReader.ResolvePresets(raw, g => presets.GetValueOrDefault(g));
        Console.WriteLine($"Lieux : {pois.Count} ; " + string.Join(", ", pois.GroupBy(p => p.Preset?.Name ?? "sans fiche").OrderBy(g => g.Key)
            .Select(g => $"{g.Key} {g.Count()}")) + $" ; visibles sur la carte {pois.Count(p => p.IsVisibleOnStarmap)} ({sw.Elapsed.TotalSeconds:F1} s)");

        var (a, b) = PlanetTerrainLoader.FitLandFromPlaces(data, pois.Select(p => (p.X, p.Y, p.Z)), ale.TerrainRadius);
        data.Land = PlanetTerrainLoader.ComputeLand(data, a, b);
        Console.WriteLine($"Terres : altitude = {a.ToString("R", CultureInfo.InvariantCulture)}·E + {b.ToString("R", CultureInfo.InvariantCulture)} ; " +
                          $"{data.Land.Count(x => x)} pixels");

        if (args.Contains("--list-assets"))
        {
            var cat = PlanetGeoCatalog.Load(source);
            for (var g = 0; g < data.Ale.GeologySetGuids.Count; g++)
            {
                var set = cat.Geologies[data.Ale.GeologySetGuids[g]];
                Console.WriteLine($"géologie {g} {set.Name} : {set.ScatteredAssets.Count} modèles, probas [{string.Join(" ", set.SizeProbabilities.Select(p => p.ToString("G3")))}]" +
                                  $" nb [{string.Join(" ", set.SizeNumberOfAssets)}]");
                for (var i = 0; i < set.ScatteredAssets.Count; i++)
                {
                    var ga = cat.Assets.GetValueOrDefault(set.ScatteredAssets[i]);
                    Console.WriteLine(ga is null
                        ? $"  {i,2} ? {set.ScatteredAssets[i]}"
                        : $"  {i,2} {ga.Name,-36} taille {ga.Size,7:F3} affl {ga.AggregateSize:F3}-{ga.AggregateSizeMax:F3} sol {ga.MaxSoilDepth:F2} pente {ga.SlopeMinDeg}-{ga.SlopeMaxDeg} " +
                          $"{ga.PromotionType} couvre-sol {ga.GroundCover} minable '{ga.MineableCfgPath}'");
                }
            }
            return 0;
        }

        if (args.Contains("--list-tags"))
        {
            foreach (var d in PlanetDistributionThresholds.Compute(data, PlanetGeoCatalog.Load(source)).Where(d => d.IsTagSet))
            {
                Console.WriteLine($"{d.Index,2} {d.Distribution.Name,-20} {(PlanetBiomeTag)d.Distribution.BiomeMask,-30} classe {d.Distribution.EntityClass} " +
                                  $"(nulle : {d.HasNullEntityClass}) seuil {d.Threshold:G6}");
            }
            return 0;
        }

        if (args.Contains("--sntp"))
        {
            using var ntp = new StarXelem.Services.Position.SntpNetworkTimeService(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<StarXelem.Services.Position.SntpNetworkTimeService>.Instance);
            var ok = await ntp.SyncAsync();
            Console.WriteLine(ok
                ? $"SNTP {ntp.Server} : horloge du PC en avance de {-ntp.Offset!.Value.TotalSeconds:F3} s, aller-retour {ntp.RoundTrip!.Value.TotalMilliseconds:F0} ms"
                : "SNTP : aucun serveur ne répond");
            var frame = PlanetFrame.ReadNyx1(source);
            Console.WriteLine($"Repère de Nyx I : centre {frame.CenterX:F4} / {frame.CenterY:F4} / {frame.CenterZ:F4} m, axe {frame.AxisX}/{frame.AxisY}/{frame.AxisZ}, " +
                              $"un tour en {frame.RotationPeriodHours} h, θ = {frame.Theta(System.DateTime.UtcNow + (ntp.Offset ?? TimeSpan.Zero)) % 360:F4}° maintenant");
            return ok ? 0 : 1;
        }

        if (args.Contains("--find-frame"))
        {
            foreach (var sp in new[] { "data/objectcontainers/pu/system/nyx/nyxsystem.socpak", PlanetId.Nyx1.SocpakPath })
            {
                var files = source.ReadSocpak(sp, _ => true);
                Console.WriteLine($"{sp} : {files.Count} fichiers");
                foreach (var (path, bytes) in files)
                {
                    foreach (var key in new[] { "planetRotationSpeed", "planetAxis", "planetRadius", "name=\"nyx1\"", "entityName=\"nyx1\"", "nyx1" })
                    {
                        var i = bytes.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(key));
                        if (i >= 0 && (key != "nyx1" || path.EndsWith("nyxsystem.xml", StringComparison.Ordinal)))
                        {
                            var s = Math.Max(0, i - 200);
                            Console.WriteLine($"  {path} [{key}] @{i} : {System.Text.Encoding.ASCII.GetString(bytes, s, Math.Min(500, bytes.Length - s)).Replace('\0', '.')}");
                            break;
                        }
                    }
                }
            }
            return 0;
        }

        if (args.Contains("--list-resources"))
        {
            var cat = PlanetGeoCatalog.Load(source);
            var placement = new PlanetRockPlacement(new PlanetTerrain(data), cat);
            foreach (var d in PlanetDistributionThresholds.Compute(data, cat))
            {
                var res = cat.Resources.GetValueOrDefault(d.Resource.PlanetResourceGuid);
                var cfgs = placement.Models.SelectMany(m => m).Where(m => PlanetRockPlacement.Carries(m.Asset, d.Distribution))
                    .Select(m => m.Asset.MineableCfgPath).Distinct();
                Console.WriteLine($"{d.Index};{d.Resource.PlanetResourceGuid};{res?.Name};{res?.Minable};{d.Distribution.DistType};{d.Distribution.Name};" +
                                  string.Join('|', cfgs));
            }
            return 0;
        }

        if (args.Contains("--all-rocks"))
        {
            return RunAllRocks(source, data, args.Contains("--conf"));
        }

        if (args.Contains("--rocks"))
        {
            return RunRocks(source, data, args.FirstOrDefault(x => x.StartsWith("--rocksref=", StringComparison.Ordinal))?["--rocksref=".Length..]);
        }

        if (args.Contains("--loose-compare"))
        {
            return RunLooseCompare(source, data, pois, args.FirstOrDefault(x => x.StartsWith("--near=", StringComparison.Ordinal))?["--near=".Length..]);
        }

        if (args.Contains("--biome-sample"))
        {
            if (args.Contains("--cull-levels"))
            {
                return RunCullLevels(p4kService, source, ale);
            }
            return RunBiomeSample(source, data);
        }

        var cellsArg = args.FirstOrDefault(x => x.StartsWith("--cells", StringComparison.Ordinal));
        if (cellsArg is not null)
        {
            string? Opt(string name) => args.FirstOrDefault(x => x.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
            return RunCells(source, data, cellsArg.Contains('=') ? cellsArg[(cellsArg.IndexOf('=') + 1)..] : null, Opt("--cells-ref"), Opt("--contested-out"));
        }

        var refDir = args.FirstOrDefault(x => x.StartsWith("--ref=", StringComparison.Ordinal))?["--ref=".Length..];
        if (refDir is null)
        {
            return 0;
        }

        var errors = 0;
        var catalog = PlanetGeoCatalog.Load(source);
        errors += CompareCatalog(Path.Combine(refDir, "nyx1-ref-distributions.csv"), catalog, ale);
        errors += CompareThresholds(Path.Combine(refDir, "nyx1-ref-seuils.csv"), PlanetDistributionThresholds.Compute(data, catalog));
        errors += CompareStats(Path.Combine(refDir, "nyx1-ref-stats.json"), data, pois);
        errors += ComparePlaces(Path.Combine(refDir, "nyx1-ref-lieux.csv"), pois);
        errors += CompareTerrain(Path.Combine(refDir, "nyx1-ref-terrain.csv"), new PlanetTerrain(data));
        Console.WriteLine(errors == 0 ? "RÉFÉRENCE : tout concorde." : $"RÉFÉRENCE : {errors} écart(s).");
        Console.WriteLine($"Durée totale {sw.Elapsed.TotalSeconds:F1} s");
        return errors == 0 ? 0 : 1;
    }

    private static int CompareStats(string path, PlanetTerrainData data, List<PlanetPoi> pois)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var r = doc.RootElement;
        var errors = 0;

        void Check(string name, long expected, long actual)
        {
            var ok = expected == actual;
            errors += ok ? 0 : 1;
            Console.WriteLine($"  {(ok ? "ok " : "ÉCART")} {name} : attendu {expected}, obtenu {actual}");
        }

        void CheckCounts(string name, byte[] values, int bins)
        {
            var expected = r.GetProperty(name).EnumerateArray().Select(x => x.GetInt64()).ToArray();
            var actual = new long[Math.Max(bins, expected.Length)];
            foreach (var v in values)
            {
                actual[v]++;
            }
            for (var i = 0; i < expected.Length; i++)
            {
                Check($"{name}[{i}]", expected[i], actual[i]);
            }
        }

        Console.WriteLine("Statistiques :");
        Check("land_pixels", r.GetProperty("land_pixels").GetInt64(), data.Land.Count(x => x));
        CheckCounts("geo_counts", data.Geology, 4);
        CheckCounts("soil_counts", data.Soil, 5);
        CheckCounts("eco_counts", data.Ale.EcoIndex, 16);
        Check("lieux", r.GetProperty("lieux").GetInt64(), pois.Count);
        foreach (var t in r.GetProperty("lieux_par_type").EnumerateObject())
        {
            Check($"lieux de type {t.Name}", t.Value.GetInt64(), pois.Count(p => p.LocationType == t.Name));
        }
        Check("hubs", r.GetProperty("hubs").GetInt64(), pois.Count(p => p.IsVisibleOnStarmap));
        return errors;
    }

    private static int ComparePlaces(string path, List<PlanetPoi> pois)
    {
        var rows = ReadCsv(path);
        var errors = 0;
        var max = 0.0;
        if (rows.Count != pois.Count)
        {
            Console.WriteLine($"  ÉCART lieux : {rows.Count} attendus, {pois.Count} lus");
            return 1;
        }
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var p = pois[i];
            if (r["name"] != p.EntityName || r["locationType"] != p.LocationType)
            {
                errors++;
                if (errors <= 5)
                {
                    Console.WriteLine($"  ÉCART lieu {i} : {r["name"]} / {p.EntityName}");
                }
                continue;
            }
            var d = Math.Sqrt(Sq(Num(r["x"]) - p.X) + Sq(Num(r["y"]) - p.Y) + Sq(Num(r["z"]) - p.Z));
            max = Math.Max(max, d);
        }
        var okPos = max < 1e-3;
        Console.WriteLine($"Lieux : {rows.Count} comparés, {errors} nom(s) différent(s), écart de position max {max:E2} m {(okPos ? "ok" : "ÉCART")}");
        return errors + (okPos ? 0 : 1);
    }

    private static int CompareTerrain(string path, PlanetTerrain t)
    {
        var rows = ReadCsv(path);
        var d = t.Data;
        var cols = new Dictionary<string, (double Tol, double Max, int Bad)>();

        void Cmp(string col, double expected, double actual, double tol)
        {
            var e = Math.Abs(expected - actual);
            var c = cols.GetValueOrDefault(col, (tol, 0, 0));
            cols[col] = (tol, Math.Max(c.Max, e), c.Bad + (e > tol ? 1 : 0));
        }

        var sw = Stopwatch.StartNew();
        foreach (var r in rows)
        {
            var face = int.Parse(r["face"], CultureInfo.InvariantCulture);
            var u = Num(r["u"]);
            var v = Num(r["v"]);
            var p = t.CubeToSphere(face, u, v);
            Cmp("px", Num(r["px"]), p.X, 1e-15);
            Cmp("py", Num(r["py"]), p.Y, 1e-15);
            Cmp("pz", Num(r["pz"]), p.Z, 1e-15);
            var c = t.Context(p);
            var k = c.Iv0 * d.Ale.SplatWidth + c.Iu0;
            Cmp("eco", Num(r["eco"]), d.Ale.EcoIndex[k], 0);
            Cmp("ro", Num(r["ro"]), d.Ale.RandomOffset[k], 0);
            Cmp("agregat", Num(r["agregat"]), t.Aggregate(c), 1e-12);
            Cmp("melange_b", Num(r["melange_b"]), t.LocalSoilRaw(c), 1e-9);
            Cmp("solglobal", Num(r["solglobal"]), t.GlobalSoil(c), 1e-12);
            Cmp("sol", Num(r["sol"]), t.SoilDepth(c), 1e-12);
            Cmp("altloc", Num(r["altloc"]), t.LocalAltitude(c), 1e-9);
            Cmp("altglobal", Num(r["altglobal"]), t.GlobalAltitude(c), 1e-9);
            Cmp("pente", Num(r["pente"]), t.Slope(face, u, v), 1e-9);
            Cmp("couche", Num(r["couche"]), t.MediumLayer(face, u, v, p), 1e-9);
            var z = PlanetTerrain.ZoneIndex(p);
            Cmp("geo", Num(r["geo"]), d.Geology[z], 0);
            Cmp("soil", Num(r["soil"]), d.Soil[z], 0);
            Cmp("ss", Num(r["ss"]), d.SoilSubZone[z], 0);
            Cmp("land", Num(r["land"]), d.Land[PlanetTerrain.LandIndex(p)] ? 1 : 0, 0);
        }

        Console.WriteLine($"Terrain : {rows.Count} points ({sw.Elapsed.TotalMilliseconds:F0} ms)");
        var errors = 0;
        foreach (var (col, (tol, max, bad)) in cols)
        {
            errors += bad;
            Console.WriteLine($"  {(bad == 0 ? "ok " : "ÉCART")} {col,-10} écart max {max:E2} (tolérance {tol:E0}), {bad} point(s) hors tolérance");
        }
        return errors;
    }

    /// <summary>Constantes de savrilium.py : taille, affleurement minimal des 12 modèles de rochers, probabilités de taille par géologie.</summary>
    private static readonly double[] RefSizes = [1.07569, 1.32275, 1.69105, 2.67218, 3.64966, 4.56265, 5.63184, 7.21544, 9.59724, 9.3436, 12.9445, 15.9058];
    private static readonly double[] RefAggMin = [.3, .325, .35, .375, .4, .43, .46, .5, .525, .55, .575, .6];
    private static readonly double[][] RefSizeProb =
    [
        [1, .846, .281, .194, .119, .256, .644, 1], [1, .846, .281, .194, .119, .239, .655, 1], [1, .846, .281, .194, .119, .209, .66, .989],
        [1, .798, .281, .181, .066, .309, .729, 1],
    ];

    private static int CompareCatalog(string path, PlanetGeoCatalog cat, PlanetAle ale)
    {
        var errors = 0;
        Console.WriteLine($"Catalogue : {cat.Resources.Count} ressources, {cat.Geologies.Count} géologies, {cat.Assets.Count} modèles");
        for (var g = 0; g < ale.GeologySetGuids.Count; g++)
        {
            if (!cat.Geologies.TryGetValue(ale.GeologySetGuids[g], out var geo))
            {
                Console.WriteLine($"  ÉCART géologie {g} introuvable : {ale.GeologySetGuids[g]}");
                errors++;
                continue;
            }
            var ok = geo.SizeProbabilities.SequenceEqual(RefSizeProb[g]);
            errors += ok ? 0 : 1;
            var rocks = geo.ScatteredAssets.Select(a => cat.Assets.GetValueOrDefault(a)).OfType<PlanetGeoAsset>().ToList();
            Console.WriteLine($"  {(ok ? "ok " : "ÉCART")} géologie {g} {geo.Name} : probabilités [{string.Join(", ", geo.SizeProbabilities)}], " +
                              $"{geo.ScatteredAssets.Count} modèles dont {rocks.Count} lus, {rocks.Count(r => r.MineableCfgPath.Length > 0)} minables");
            foreach (var r in rocks.Where(r => r.MineableCfgPath.Length > 0))
            {
                var i = Array.IndexOf(RefSizes, r.Size);
                var okr = i >= 0 && RefAggMin[i] == r.AggregateSize && Math.Abs(2 - RefAggMin[i] - r.AggregateSizeMax) < 1e-12;
                errors += okr ? 0 : 1;
                if (g == 0 || !okr)
                {
                    Console.WriteLine($"    {(okr ? "ok " : "ÉCART")} {r.Name,-22} taille {r.Size,-8} affleurement {r.AggregateSize}–{r.AggregateSizeMax} " +
                                      $"sol ≤ {r.MaxSoilDepth} m pente {r.SlopeMinDeg}–{r.SlopeMaxDeg}° échelle {r.RandomScaleMin}–{r.RandomScaleMax}");
                }
            }
        }

        var zones = cat.ResourceZones(ale);
        var rows = ReadCsv(path);
        var bad = 0;
        for (var i = 0; i < Math.Max(rows.Count, zones.Count); i++)
        {
            var r = i < rows.Count ? rows[i] : null;
            var z = i < zones.Count ? zones[i] : null;
            var same = r is not null && z is not null && r["ressource"] == z.ResourceName && r["type"] == z.Distribution.DistType && r["nom"] == z.Distribution.Name
                       && int.Parse(r["id"], CultureInfo.InvariantCulture) == z.ZoneId && int.Parse(r["debut"], CultureInfo.InvariantCulture) == z.Start
                       && int.Parse(r["fin"], CultureInfo.InvariantCulture) == z.End && Num(r["densite"]) == z.Distribution.Density;
            if (!same)
            {
                bad++;
                Console.WriteLine($"  ÉCART distribution {i} : attendu {(r is null ? "—" : string.Join(' ', r.Values.Take(7)))}, " +
                                  $"obtenu {(z is null ? "—" : $"{z.ResourceName} {z.Distribution.DistType} {z.Distribution.Name} {z.ZoneId} {z.Start} {z.End} {z.Distribution.Density}")}");
            }
        }
        Console.WriteLine($"  {(bad == 0 ? "ok " : "ÉCART")} {zones.Count} distributions par géologie ou par sol comparées, {bad} écart(s)");
        return errors + bad;
    }

    /// <summary>Énumère les cellules gagnantes, mesure la durée et compare le savrilium à <c>sim/savr.bin</c> (triplets int32 cx, cy, u24).</summary>
    /// <summary>
    /// <c>--rocks [--rocksref=dossier]</c> : rochers du savrilium (étape 3) ; avec <c>--rocksref</c>, comparaison rocher par rocher à
    /// <c>savr_roche_0.csv</c> (sans la règle) et <c>savr_roche_6.csv</c> (avec), extraits des <c>.npz</c> du Python
    /// (colonnes face, cx, cy, tirage/seuil, u, v, altitude, modèle, niveau, affleurement, sol, pente, géologie, poids).
    /// </summary>
    private static int RunRocks(PlanetFileSource source, PlanetTerrainData data, string? refDir)
    {
        var catalog = PlanetGeoCatalog.Load(source);
        var draws = PlanetDistributionThresholds.Compute(data, catalog);
        var terrain = new PlanetTerrain(data);
        var savr = draws.First(d => d.Index == 14);
        var sw = Stopwatch.StartNew();
        var res = PlanetCellWinners.Compute(terrain, draws, catalog.ResourceZones(data.Ale));
        Console.WriteLine($"Cellules gagnantes : {res.Cells.Length} en {sw.Elapsed.TotalSeconds:F1} s ; savrilium perdues au départage : " +
                          $"{res.LostToTieBreak.GetValueOrDefault(14)}");
        sw.Restart();
        var placement = new PlanetRockPlacement(terrain, catalog);
        Console.WriteLine($"Niveaux des points : {string.Join(", ", placement.Levels(savr.Distribution))}");
        var rocks = placement.Place(savr, res.Cells);
        var without = rocks.Where(r => r.WithoutRule).ToArray();
        var with = rocks.Where(r => r.WithRule).ToArray();
        var clusters = placement.Clusters(with);
        Console.WriteLine($"Rochers : {without.Length} sans la règle ({without.Select(r => (r.Face, r.Cx, r.Cy)).Distinct().Count()} cellules), " +
                          $"{with.Length} avec ({clusters.Length} amas) en {sw.Elapsed.TotalSeconds:F1} s ; modèles non gérés : {placement.UnsupportedModels}");
        if (refDir is null)
        {
            return 0;
        }
        using (var w = new StreamWriter(Path.Combine(refDir, "csharp_rochers.csv")))
        {
            var inv = CultureInfo.InvariantCulture;
            foreach (var r in rocks)
            {
                var a = placement.Model(r.Model).Asset;
                w.WriteLine(string.Join(';', new object[] { r.Face, r.Cx, r.Cy, r.Level, placement.Model(r.Model).Rank, r.Weight, r.KeepDraw, r.DrawRatio, r.Aggregate,
                    a.AggregateSize, a.AggregateSizeMax, r.Soil, a.MaxSoilDepth, r.SlopeDeg, r.WithoutRule ? 1 : 0, r.WithRule ? 1 : 0 }.Select(o => Convert.ToString(o, inv))));
            }
        }
        var errors = CompareRocks("sans la règle", without, Path.Combine(refDir, "savr_roche_0.csv"), placement, res);
        errors += CompareRocks("avec la règle", with, Path.Combine(refDir, "savr_roche_6.csv"), placement, res);

        // confiance : 9 variantes, comparées à savr_robust.csv (cellule, puis présence dans chaque variante)
        sw.Restart();
        var conf = placement.Confidence(savr, res.Cells, rocks);
        Console.WriteLine($"Confiance (9 variantes) en {sw.Elapsed.TotalSeconds:F1} s : " +
                          string.Join(", ", conf.Values.GroupBy(v => v).OrderByDescending(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
        var robustPath = Path.Combine(refDir, "savr_robust.csv");
        if (File.Exists(robustPath))
        {
            var ratio = rocks.GroupBy(r => (r.Face, r.Cx, r.Cy)).ToDictionary(g => g.Key, g => g.First().DrawRatio);
            int same = 0, total = 0, shownConf = 0;
            var confusion = new int[3, 3];
            foreach (var l in File.ReadLines(robustPath))
            {
                var v = l.Split(';').Select(int.Parse).ToArray();
                var key = ((byte)v[0], v[1], v[2]);
                if (!conf.TryGetValue(key, out var mine))
                {
                    continue;
                }
                var flags = v[3..];
                var theirs = flags.All(x => x == 1) && ratio[key] < .983 ? PlanetRockConfidence.Strong
                    : flags.Take(7).Sum() >= 5 ? PlanetRockConfidence.Medium : PlanetRockConfidence.Weak;
                total++;
                confusion[(int)theirs, (int)mine]++;
                if (theirs == mine)
                {
                    same++;
                }
                else if (shownConf++ < 6)
                {
                    Console.WriteLine($"    écart : cellule {key} Python {theirs} [{string.Join("", flags)}] C# {mine}");
                }
            }
            Console.WriteLine($"  confiance identique au Python : {same} / {total} ; matrice (Python en ligne, C# en colonne ; faible, moyenne, forte) : " +
                              string.Join(" | ", Enumerable.Range(0, 3).Select(i => string.Join(" ", Enumerable.Range(0, 3).Select(j => confusion[i, j])))));
            errors += same == total ? 0 : 1;
        }
        return errors == 0 ? 0 : 1;
    }

    private static int CompareRocks(string label, PlanetRock[] mine, string refPath, PlanetRockPlacement placement, PlanetCellWinnersResult res)
    {
        var inv = CultureInfo.InvariantCulture;
        var theirs = File.ReadLines(refPath).Select(l => l.Split(';').Select(x => double.Parse(x, inv)).ToArray()).ToArray();
        var mineByKey = mine.GroupBy(r => (r.Face, r.Cx, r.Cy, r.Level)).ToDictionary(g => g.Key, g => g.ToList());
        var winners = res.Cells.Where(c => c.Distribution == 14).Select(c => (c.Face, c.Cx, c.Cy)).ToHashSet();
        int found = 0, model = 0, missingCell = 0, shown = 0;
        double maxAlt = 0, maxSlope = 0, maxAgg = 0;
        var matched = new HashSet<PlanetRock>();
        foreach (var t in theirs)
        {
            var match = mineByKey.GetValueOrDefault(((byte)t[0], (int)t[1], (int)t[2], (byte)t[8]))?
                .FirstOrDefault(x => Math.Abs(x.U - t[4]) < 1e-3 && Math.Abs(x.V - t[5]) < 1e-3);
            if (match is { } m0)
            {
                matched.Add(m0);
            }
            if (match is not { } r)
            {
                if (!winners.Contains(((byte)t[0], (int)t[1], (int)t[2])))
                {
                    missingCell++;
                }
                else if (shown++ < 8)
                {
                    Console.WriteLine($"    absent : face {t[0]} cellule {t[1]},{t[2]} niveau {t[8]} modèle {t[7]} poids {t[13]:F4} affl {t[9]:F4} sol {t[10]:F3} pente {t[11]:F2}");
                }
                continue;
            }
            found++;
            if (placement.Model(r.Model).Rank == (int)t[7])
            {
                model++;
            }
            maxAlt = Math.Max(maxAlt, Math.Abs(r.Altitude - t[6]));
            maxSlope = Math.Max(maxSlope, Math.Abs(r.SlopeDeg - t[11]));
            maxAgg = Math.Max(maxAgg, Math.Abs(r.Aggregate - t[9]));
        }
        var extra = mine.Where(r => !matched.Contains(r)).ToArray();
        Console.WriteLine($"  {label} : Python {theirs.Length}, C# {mine.Length} ; retrouvés {found} (même modèle {model}), absents dont la cellule n'est pas " +
                          $"gagnante en C# {missingCell}, en trop {extra.Length}");
        Console.WriteLine($"    écarts max : altitude {maxAlt:G3} m, pente {maxSlope:G3}°, affleurement {maxAgg:G3}");
        foreach (var r in extra.Take(8))
        {
            Console.WriteLine($"    en trop : face {r.Face} cellule {r.Cx},{r.Cy} niveau {r.Level} modèle {placement.Model(r.Model).Rank} poids {r.Weight:F4} " +
                              $"affl {r.Aggregate:F4} sol {r.Soil:F3} pente {r.SlopeDeg:F2} roche {r.BareRock}");
        }
        return found == theirs.Length && extra.Length == 0 && model == found ? 0 : 1;
    }

    /// <summary>
    /// <c>--all-rocks [--conf]</c> (étape 4) : rochers de toutes les distributions (étiquettes Loose Rock et eau stagnante comprises), avec
    /// durée et volume par distribution ; <c>--conf</c> ajoute la confiance (9 variantes) et sa durée.
    /// </summary>
    private static int RunAllRocks(PlanetFileSource source, PlanetTerrainData data, bool withConfidence)
    {
        var catalog = PlanetGeoCatalog.Load(source);
        var draws = PlanetDistributionThresholds.Compute(data, catalog);
        var terrain = new PlanetTerrain(data);
        var tags = new PlanetBiomeTags(terrain, catalog);
        var total = Stopwatch.StartNew();
        var sw = Stopwatch.StartNew();
        var res = PlanetCellWinners.Compute(terrain, draws, catalog.ResourceZones(data.Ale), tags: tags);
        Console.WriteLine($"Cellules gagnantes : {res.Cells.Length} en {sw.Elapsed.TotalSeconds:F1} s");
        var placement = new PlanetRockPlacement(terrain, catalog);
        Console.WriteLine("n°;ressource;type;nom;tailles;niveaux;en zone;gagnantes;rochers sans règle;amas sans règle;rochers avec;amas avec;" +
                          "forte;moyenne;faible;non gérés;durée (s);durée confiance (s)");
        long rocksWithout = 0, rocksWith = 0, clustersWithout = 0, clustersWith = 0;
        foreach (var d in draws)
        {
            var levels = placement.Levels(d.Distribution);
            var owned = res.Cells.Count(c => c.Distribution == d.Index);
            sw.Restart();
            var rocks = levels.Length == 0 ? [] : placement.Place(d, res.Cells);
            var time = sw.Elapsed.TotalSeconds;
            var cw = rocks.Where(r => r.WithoutRule).Select(r => (r.Face, r.Cx, r.Cy)).Distinct().Count();
            var ww = rocks.Where(r => r.WithRule).Select(r => (r.Face, r.Cx, r.Cy)).Distinct().Count();
            string strong = "", medium = "", weak = "", confTime = "";
            if (withConfidence && rocks.Length > 0)
            {
                sw.Restart();
                var conf = placement.Confidence(d, res.Cells, rocks);
                confTime = sw.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);
                var withCells = rocks.Where(r => r.WithRule).Select(r => (r.Face, r.Cx, r.Cy)).ToHashSet();
                strong = conf.Count(kv => withCells.Contains(kv.Key) && kv.Value == PlanetRockConfidence.Strong).ToString();
                medium = conf.Count(kv => withCells.Contains(kv.Key) && kv.Value == PlanetRockConfidence.Medium).ToString();
                weak = conf.Count(kv => withCells.Contains(kv.Key) && kv.Value == PlanetRockConfidence.Weak).ToString();
            }
            rocksWithout += rocks.Count(r => r.WithoutRule);
            rocksWith += rocks.Count(r => r.WithRule);
            clustersWithout += cw;
            clustersWith += ww;
            Console.WriteLine(string.Join(';', d.Index, catalog.Resources.TryGetValue(d.Resource.PlanetResourceGuid, out var pr) ? pr.Name : "?", d.Distribution.DistType, d.Distribution.Name,
                $"{d.Distribution.AssetSizeMin:G3}-{d.Distribution.AssetSizeMax:G3}", string.Join(' ', levels), res.Stats.TryGetValue(d.Index, out var st) ? st.InZone : 0, owned,
                rocks.Count(r => r.WithoutRule), cw, rocks.Count(r => r.WithRule), ww, strong, medium, weak, levels.Length == 0 ? 0 : placement.UnsupportedModels,
                time.ToString("F1", CultureInfo.InvariantCulture), confTime));
        }
        Console.WriteLine($"Total : {rocksWithout} rochers / {clustersWithout} amas sans la règle, {rocksWith} rochers / {clustersWith} amas avec, " +
                          $"en {total.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    private static int RunCells(PlanetFileSource source, PlanetTerrainData data, string? savrBin, string? cellsRef, string? contestedOut)
    {
        var errors = 0;
        var catalog = PlanetGeoCatalog.Load(source);
        var draws = PlanetDistributionThresholds.Compute(data, catalog);
        var terrain = new PlanetTerrain(data);
        var savr = draws.First(d => d.Index == 14);

        var sw = Stopwatch.StartNew();
        var cand = PlanetCellDraw.Candidates(savr.Index, savr.Threshold);
        Console.WriteLine($"Savrilium : {cand.Length} cellules sous ⌈p·2²⁴⌉ en {sw.Elapsed.TotalSeconds:F2} s");
        if (savrBin is not null)
        {
            var raw = File.ReadAllBytes(savrBin);
            var ints = MemoryMarshal.Cast<byte, int>(raw);
            var refCells = new PlanetCell[ints.Length / 3];
            for (var i = 0; i < refCells.Length; i++)
            {
                refCells[i] = new PlanetCell(ints[3 * i], ints[3 * i + 1], (uint)ints[3 * i + 2]);
            }
            Array.Sort(refCells, (x, y) => x.Key.CompareTo(y.Key));
            var same = refCells.Length == cand.Length && refCells.AsSpan().SequenceEqual(cand);
            Console.WriteLine($"  savr.bin : {refCells.Length} triplets ; {(same ? "identique" : "DIFFÉRENT")}");
            errors += same ? 0 : 1;
        }

        sw.Restart();
        var zones = catalog.ResourceZones(data.Ale);
        var res = PlanetCellWinners.Compute(terrain, draws, zones, m => Console.WriteLine($"    {m}"));
        Console.WriteLine($"Distributions de géologie et de sol : {res.Cells.Length} cellules retenues en {sw.Elapsed.TotalSeconds:F1} s ; " +
                          $"{res.Contested} disputées");
        foreach (var (i, (c, w, z)) in res.Stats.OrderBy(e => e.Key))
        {
            var kept = res.Cells.LongCount(x => x.Distribution == i);
            Console.WriteLine($"  {i,2} {draws[i].Distribution.Name,-14} sous le seuil {c,9} ; gagnantes (6 faces) {w,9} ; dans la zone {z,8} ; " +
                              $"perdues au départage {res.LostToTieBreak.GetValueOrDefault(i),5} ; retenues {kept,8}");
        }
        if (cellsRef is not null)
        {
            errors += CompareRegions(cellsRef, res.Cells);
        }
        if (contestedOut is not null)
        {
            var sample = res.Cells.Where(c => c.Contenders > 1).Where((_, i) => i % 40 == 0).ToList();
            File.WriteAllLines(contestedOut, sample.Select(c => $"{c.Face};{c.Cx};{c.Cy};{c.Distribution};{c.Contenders}"));
            Console.WriteLine($"  {sample.Count} cellules disputées écrites dans {contestedOut}");
        }
        var savrZone = res.Stats[14].InZone;
        Console.WriteLine($"  savrilium dans la zone : {savrZone} (Python 1507422) {(savrZone == 1507422 ? "ok" : "ÉCART")}");
        errors += savrZone == 1507422 ? 0 : 1;

        sw.Restart();
        foreach (var d in draws.Where(d => d.IsTagSet))
        {
            var t = Stopwatch.StartNew();
            var n = PlanetCellDraw.CountWinners(d.Index, d.Threshold, data.Ale.TerrainRadius);
            Console.WriteLine($"  {d.Index,2} {d.Distribution.Name,-44} {n,12} cellules par face, sans condition ({t.Elapsed.TotalSeconds:F1} s)");
        }
        Console.WriteLine($"Étiquettes : {sw.Elapsed.TotalSeconds:F1} s");
        Console.WriteLine(errors == 0 ? "CELLULES : tout concorde." : $"CELLULES : {errors} écart(s).");
        return errors == 0 ? 0 : 1;
    }
    /// <summary>Compare les cellules retenues aux régions de <c>autour.py gagnantes</c> (lignes <c>region</c> puis <c>cell</c>).</summary>
    private static int CompareRegions(string path, PlanetWinningCell[] cells)
    {
        var lines = File.ReadAllLines(path).Skip(1).Select(l => l.Split(';').Select(x => int.Parse(x is "region" or "cell" ? "0" : x, CultureInfo.InvariantCulture)).ToArray()
            .Prepend(l.StartsWith("region", StringComparison.Ordinal) ? 0 : 1).ToArray()).ToList();
        var bad = 0;
        var regions = lines.Where(l => l[0] == 0).ToList();
        var expected = lines.Where(l => l[0] == 1).Select(l => (l[2], l[3], l[4], l[5])).ToHashSet();
        foreach (var r in regions)
        {
            int face = r[2], x0 = r[3], x1 = r[4], y0 = r[5], y1 = r[6];
            var mine = cells.Where(c => c.Face == face && c.Cx >= x0 && c.Cx <= x1 && c.Cy >= y0 && c.Cy <= y1)
                .Select(c => (face, c.Cx, c.Cy, (int)c.Distribution)).ToHashSet();
            var theirs = expected.Where(e => e.Item1 == face && e.Item2 >= x0 && e.Item2 <= x1 && e.Item3 >= y0 && e.Item3 <= y1).ToHashSet();
            var miss = theirs.Except(mine).Count();
            var extra = mine.Except(theirs).Count();
            bad += miss + extra;
            Console.WriteLine($"  région face {face} [{x0}, {x1}] × [{y0}, {y1}] : Python {theirs.Count}, C# {mine.Count}, manquantes {miss}, en trop {extra}");
        }
        return bad == 0 ? 0 : 1;
    }
    /// <summary>
    /// Niveau de naissance des modèles de rochers de Nyx I, calculé comme le jeu :
    /// cull = r × 540 / (2·tan 30° × √5) × multiplicateur du chemin (<c>FUN_1474b0af0</c>, <c>FUN_147258f20</c>, <c>FUN_1474b95d0</c>),
    /// r = demi-diagonale de la boîte englobante du <c>.cgf</c> ; niveau = ⌊log2(2R / max(1, cull × échelle max × 0,8 × f))⌋ + 1
    /// avec f = tan(0,47996554) × 4 × 0,8 (<c>FUN_1429ede50</c>).
    /// </summary>
    private const int BoundsAt = 24;

    private static int RunCullLevels(IP4kService p4kService, PlanetFileSource source, PlanetAle ale)
    {
        var catalog = PlanetGeoCatalog.Load(source);
        var p4k = p4kService.RawP4kFile;
        var entries = new Dictionary<string, StarBreaker.P4k.P4kEntry>(StringComparer.Ordinal);
        foreach (var e in p4k.Entries)
        {
            var n = PlanetFileSource.Normalize(e.Name);
            if (n.EndsWith(".cgf", StringComparison.Ordinal))
            {
                entries.TryAdd(n, e);
            }
        }

        var planetSize = 2 * ale.TerrainRadius;
        var f = Math.Tan(0.47996554) * 4 * 0.8;
        var screen = 540.0 / (2 * Math.Tan(Math.PI / 6) * Math.Sqrt(5));
        Console.WriteLine($"P = {planetSize} m, f = {f:F4}, DistanceÉcran = {screen:F2} × r");

        var used = ale.GeologySetGuids.Select(g => catalog.Geologies.GetValueOrDefault(g)).OfType<PlanetGeologySet>()
            .SelectMany(g => g.ScatteredAssets.Select(a => (Geo: g.Name, Asset: a))).ToList();
        var dumped = 0;
        Console.WriteLine("géologie;modèle;minable;geomPath;size;échelle;r;mult;cull;E(max);niveau(max);niveau(min);taille patch");
        foreach (var (geo, guid) in used)
        {
            if (!catalog.Assets.TryGetValue(guid, out var a) || a.GroundCover)
            {
                continue;
            }
            var geom = PlanetFileSource.Normalize(a.GeomPath);
            if (!geom.StartsWith("data/", StringComparison.Ordinal))
            {
                geom = "data/" + geom;
            }
            double r = double.NaN;
            if (entries.TryGetValue(geom, out var entry))
            {
                using var s = p4k.OpenStream(entry);
                using var m = new MemoryStream(checked((int)entry.UncompressedSize));
                s.CopyTo(m);
                var bytes = m.ToArray();
                // En-tête #ivo : magie, version, nombre de blocs, position de la table (type, version, position sur 8 octets).
                // La lecture StarBreaker du maillage déborde (les données sont dans le .cgfm) : on ne lit que la boîte.
                var count = BitConverter.ToInt32(bytes, 8);
                var table = BitConverter.ToInt32(bytes, 12);
                for (var i = 0; i < count; i++)
                {
                    var type = BitConverter.ToUInt32(bytes, table + i * 16);
                    var offset = (int)BitConverter.ToInt64(bytes, table + i * 16 + 8);
                    if (type != 0x92914444)
                    {
                        continue;
                    }
                    if (dumped++ < 2)
                    {
                        Console.WriteLine($"  {geom} : bloc maillage v{BitConverter.ToUInt32(bytes, table + i * 16 + 4):X} à {offset}");
                        for (var k = 0; k < 24; k++)
                        {
                            var o = offset + k * 4;
                            Console.WriteLine($"    +{k * 4,3} {BitConverter.ToUInt32(bytes, o),12} {BitConverter.ToSingle(bytes, o),14:G6}");
                        }
                    }
                    var min = new System.Numerics.Vector3(BitConverter.ToSingle(bytes, offset + BoundsAt), BitConverter.ToSingle(bytes, offset + BoundsAt + 4),
                        BitConverter.ToSingle(bytes, offset + BoundsAt + 8));
                    var max = new System.Numerics.Vector3(BitConverter.ToSingle(bytes, offset + BoundsAt + 12), BitConverter.ToSingle(bytes, offset + BoundsAt + 16),
                        BitConverter.ToSingle(bytes, offset + BoundsAt + 20));
                    r = (max - min).Length() / 2;
                    break;
                }
            }
            var mult = geom.Contains("planets", StringComparison.Ordinal) && geom.Contains("geology", StringComparison.Ordinal)
                ? geom.Contains("_grp", StringComparison.Ordinal) ? 0.2 : 1.5
                : double.NaN;
            var cull = screen * r * mult;
            int Level(double scale) => (int)Math.Floor(Math.Log2(planetSize / Math.Max(1, cull * scale * 0.8 * f))) + 1;
            var lMax = Level(a.RandomScaleMax);
            Console.WriteLine(string.Join(';', geo, a.Name, a.MineableCfgPath.Length > 0 ? "oui" : "non", a.GeomPath,
                a.Size.ToString("F3", CultureInfo.InvariantCulture), $"{a.RandomScaleMin}–{a.RandomScaleMax}",
                r.ToString("F3", CultureInfo.InvariantCulture), mult.ToString(CultureInfo.InvariantCulture),
                cull.ToString("F1", CultureInfo.InvariantCulture), (cull * a.RandomScaleMax * 0.8).ToString("F1", CultureInfo.InvariantCulture),
                lMax, Level(a.RandomScaleMin), (planetSize / Math.Pow(2, lMax)).ToString("F1", CultureInfo.InvariantCulture)));
        }
        return 0;
    }

    /// <summary>Mesure des étiquettes de roche sur des tuiles de terre tirées au hasard et aux points vus en jeu.</summary>
    private static int RunBiomeSample(PlanetFileSource source, PlanetTerrainData data)
    {
        var catalog = PlanetGeoCatalog.Load(source);
        var terrain = new PlanetTerrain(data);
        var tags = new PlanetBiomeTags(terrain, catalog);
        var rnd = new Random(1);
        int land = 0, loose = 0, field = 0, gcMatters = 0, agg05 = 0;
        var sw = Stopwatch.StartNew();
        while (land < 200_000)
        {
            var face = rnd.Next(6);
            var u = (rnd.NextDouble() * 2 - 1) * terrain.Radius;
            var v = (rnd.NextDouble() * 2 - 1) * terrain.Radius;
            var p = terrain.CubeToSphere(face, u, v);
            if (!data.Land[PlanetTerrain.LandIndex(p)])
            {
                continue;
            }
            land++;
            var r = tags.At(face, (Math.Floor(u / tags.TileSize) + .5) * tags.TileSize, (Math.Floor(v / tags.TileSize) + .5) * tags.TileSize);
            loose += r.Rock >= PlanetBiomeTags.LooseRockThreshold ? 1 : 0;
            field += r.Rock >= PlanetBiomeTags.RockFieldThreshold ? 1 : 0;
            agg05 += r.Aggregate > .5 ? 1 : 0;
            gcMatters += r.Rock < PlanetBiomeTags.LooseRockThreshold && r.Aggregate > .5 ? 1 : 0;
        }
        Console.WriteLine($"{land} tuiles de terre en {sw.Elapsed.TotalSeconds:F1} s : Loose Rock {100.0 * loose / land:F1} %, Rock Field {100.0 * field / land:F1} %, " +
                          $"affleurement > 0,5 {100.0 * agg05 / land:F1} %, Loose Rock faux mais affleurement > 0,5 (couvre-sols décisifs) {100.0 * gcMatters / land:F2} %");

        foreach (var (name, x, y, z) in new[] { ("glacosite vue en jeu", -199379.5, -552958.5, 809052.8), ("aphorite et dolivine vues (joueur)", -203660.8, -555237.1, 806447.8),
                     ("dolivine (joueur)", -194639.6, -548831.0, 813142.5) })
        {
            var (face, u, v) = ToFace(x, y, z, terrain.Radius);
            var r = tags.At(face, (Math.Floor(u / tags.TileSize) + .5) * tags.TileSize, (Math.Floor(v / tags.TileSize) + .5) * tags.TileSize);
            var best = (Rock: -1.0, Dist: 0.0, Agg: 0.0);
            for (var du = -40.0; du <= 40; du += 1)
            {
                for (var dv = -40.0; dv <= 40; dv += 1)
                {
                    var q = tags.At(face, u + du, v + dv);
                    if (q.Rock > best.Rock || (q.Rock == best.Rock && Math.Sqrt(du * du + dv * dv) < best.Dist))
                    {
                        best = (q.Rock, Math.Sqrt(du * du + dv * dv), q.Aggregate);
                    }
                }
            }
            for (var lvl = 10; lvl <= 20; lvl++)
            {
                var ts = 2 * terrain.Radius / (1 << lvl);
                var q = tags.At(face, (Math.Floor(u / ts) + .5) * ts, (Math.Floor(v / ts) + .5) * ts);
                var qa = tags.AtAveraged(face, (Math.Floor(u / ts) + .5) * ts, (Math.Floor(v / ts) + .5) * ts, ts, 16);
                Console.WriteLine($"    niveau {lvl} (tuile {ts:F1} m) : roche {q.Rock:F3}, affleurement {q.Aggregate:F3}, sol {q.SoilDepth:F2} | moyenne : roche {qa.Rock:F3}, affleurement {qa.Aggregate:F3}, sol {qa.SoilDepth:F2}");
            }
            var here = tags.At(face, u, v);
            Console.WriteLine($"    au point exact : roche {here.Rock:F3}, affleurement {here.Aggregate:F3} ; maximum à ±40 m : roche {best.Rock:F3} à {best.Dist:F0} m (affleurement {best.Agg:F3})");
            Console.WriteLine($"  {name} : face {face}, roche {r.Rock:F3} (Loose Rock {(r.Rock >= .1 ? "oui" : "non")}), affleurement {r.Aggregate:F3}, " +
                              $"sol {r.SoilDepth:F2} m, pente {Math.Acos(1 - r.Slope) * 180 / Math.PI:F1}°, géologie {r.Geology}");
        }
        return 0;
    }

    /// <summary>
    /// Compare deux règles pour l'étiquette Loose Rock des distributions à étiquette : A = valeur ≥ 0,1 au centre de la tuile de niveau 13
    /// (niveau de naissance des rochers minables), B = au centre de la tuile d'au moins un niveau de 10 à 20. Compte les cellules gagnantes
    /// sur terre retenues par chaque règle et liste, près des hubs visibles, les cellules que seule B retient (points d'essai en jeu).
    /// Dépassée depuis le 2026-12-23 : le jeu lit l'étiquette au coin de la tuile de 122 m (<see cref="PlanetBiomeTags.IsLooseRockAtCell"/>).
    /// </summary>
    private static int RunLooseCompare(PlanetFileSource source, PlanetTerrainData data, List<PlanetPoi> pois, string? nearHub)
    {
        const int levelA = 13, levelMin = 10, levelMax = 20;
        var catalog = PlanetGeoCatalog.Load(source);
        var draws = PlanetDistributionThresholds.Compute(data, catalog);
        var terrain = new PlanetTerrain(data);
        var tags = new PlanetBiomeTags(terrain, catalog);
        var radius = terrain.Radius;
        var cellSize = 2 * radius / PlanetCellDraw.CellsPerSide;
        var hubs = pois.Where(p => p.IsVisibleOnStarmap).ToList();
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<long, bool>();

        bool LooseAt(int face, int level, double u0, double v0)
        {
            var ts = 2 * radius / (1L << level);
            var ix = (long)Math.Floor(u0 / ts);
            var iy = (long)Math.Floor(v0 / ts);
            var key = ((long)face << 50) | ((long)level << 44) | ((ix + (1L << 21)) << 22) | (iy + (1L << 21));
            return cache.GetOrAdd(key, _ => tags.At(face, (ix + .5) * ts, (iy + .5) * ts).Rock >= PlanetBiomeTags.LooseRockThreshold);
        }

        (double X, double Y, double Z) Position(int face, double u, double v)
        {
            var p = terrain.CubeToSphere(face, u, v);
            var r = radius + terrain.Altitude(p);
            return (p.X * r, p.Y * r, p.Z * r);
        }

        var sw = Stopwatch.StartNew();
        var looseDraws = draws.Where(d => d.IsTagSet && (d.Distribution.BiomeMask & (int)PlanetBiomeTag.LooseRock) != 0).ToList();
        if (nearHub is not null)
        {
            // toutes les cellules gagnantes (sur terre) à moins de 2 km du hub, avec la règle qui les retient
            var hub = hubs.First(h => h.DisplayName.Contains(nearHub, StringComparison.OrdinalIgnoreCase));
            var len = Math.Sqrt(hub.X * hub.X + hub.Y * hub.Y + hub.Z * hub.Z);
            var (hf, hu, hv) = ToFace(hub.X, hub.Y, hub.Z, radius);
            Console.WriteLine($"Autour de {hub.DisplayName} ({hub.X / 1000:F4} / {hub.Y / 1000:F4} / {hub.Z / 1000:F4} km), rayon 2 km :");
            foreach (var d in looseDraws)
            {
                foreach (var c in PlanetCellDraw.Winners(d.Index, d.Threshold, radius))
                {
                    var u0 = (c.Cx + .5) * cellSize;
                    var v0 = (c.Cy + .5) * cellSize;
                    if (Math.Abs(u0 - hu) > 2500 || Math.Abs(v0 - hv) > 2500)
                    {
                        continue;
                    }
                    var (x, y, z) = Position(hf, u0, v0);
                    var dist = Math.Sqrt((hub.X - x) * (hub.X - x) + (hub.Y - y) * (hub.Y - y) + (hub.Z - z) * (hub.Z - z));
                    if (dist > 2000 || !data.Land[PlanetTerrain.LandIndex(terrain.CubeToSphere(hf, u0, v0))])
                    {
                        continue;
                    }
                    var levels = Enumerable.Range(levelMin, levelMax - levelMin + 1).Where(l => LooseAt(hf, l, u0, v0)).ToList();
                    var rule = levels.Contains(levelA) ? "A et B" : levels.Count > 0 ? "B seule" : "aucune";
                    // cap depuis le hub : angle dans le plan tangent, 0° = vers le pôle nord (+Z)
                    var (nx, ny, nz) = (hub.X / len, hub.Y / len, hub.Z / len);
                    var (ex, ey, ez) = (-ny, nx, 0.0);
                    var el = Math.Sqrt(ex * ex + ey * ey);
                    (ex, ey) = (ex / el, ey / el);
                    var (qx, qy, qz) = (ny * ez - nz * ey, nz * ex - nx * ez, nx * ey - ny * ex);
                    var (dx, dy, dz) = (x - hub.X, y - hub.Y, z - hub.Z);
                    var cap = (Math.Atan2(dx * ex + dy * ey + dz * ez, dx * qx + dy * qy + dz * qz) * 180 / Math.PI + 360) % 360;
                    Console.WriteLine($"  {d.Index,2} {rule,-7} {x / 1000:F4} / {y / 1000:F4} / {z / 1000:F4} km, {dist,6:F0} m cap {cap,3:F0}°, " +
                                      $"niveaux {(levels.Count == 0 ? "-" : string.Join(' ', levels))}");
                }
            }
            return 0;
        }
        foreach (var d in looseDraws)
        {
            var t = Stopwatch.StartNew();
            var winners = PlanetCellDraw.Winners(d.Index, d.Threshold, radius);
            var others = (PlanetBiomeTag)(d.Distribution.BiomeMask & ~(int)PlanetBiomeTag.LooseRock);
            long land = 0, a = 0, b = 0;
            var onlyB = new System.Collections.Concurrent.ConcurrentBag<(int Face, int Cx, int Cy, int Level)>();
            var perLevel = new long[levelMax + 1];
            Parallel.For(0, 6 * 64, job =>
            {
                var f = job / 64;
                var k0 = (int)((long)winners.Length * (job % 64) / 64);
                var k1 = (int)((long)winners.Length * (job % 64 + 1) / 64);
                long nLand = 0, nA = 0, nB = 0;
                var lv = new long[levelMax + 1];
                for (var k = k0; k < k1; k++)
                {
                    var c = winners[k];
                    var u0 = (c.Cx + .5) * cellSize;
                    var v0 = (c.Cy + .5) * cellSize;
                    if (!data.Land[PlanetTerrain.LandIndex(terrain.CubeToSphere(f, u0, v0))])
                    {
                        continue;
                    }
                    nLand++;
                    var first = -1;
                    for (var l = levelMin; l <= levelMax; l++)
                    {
                        if (LooseAt(f, l, u0, v0))
                        {
                            lv[l]++;
                            if (first < 0)
                            {
                                first = l;
                            }
                        }
                    }
                    var inA = LooseAt(f, levelA, u0, v0);
                    nA += inA ? 1 : 0;
                    nB += first >= 0 ? 1 : 0;
                    if (first >= 0 && !inA)
                    {
                        onlyB.Add((f, c.Cx, c.Cy, first));
                    }
                }
                Interlocked.Add(ref land, nLand);
                Interlocked.Add(ref a, nA);
                Interlocked.Add(ref b, nB);
                for (var l = 0; l <= levelMax; l++)
                {
                    Interlocked.Add(ref perLevel[l], lv[l]);
                }
            });
            Console.WriteLine($"{d.Index,2} {d.Distribution.Name}, autres étiquettes exigées : {(others == 0 ? "aucune" : others.ToString())}");
            Console.WriteLine($"   gagnantes sur terre {land} ; A (niveau {levelA}) {a} ; B (niveaux {levelMin}-{levelMax}) {b} ; B seule {b - a} " +
                              $"({(b == 0 ? 0 : 100.0 * (b - a) / b):F1} % de B) ; {t.Elapsed.TotalSeconds:F1} s");
            Console.WriteLine("   cellules retenues par niveau : " + string.Join(", ", Enumerable.Range(levelMin, levelMax - levelMin + 1).Select(l => $"{l}:{perLevel[l]}")));
            var tests = onlyB.Select(c =>
                {
                    var (x, y, z) = Position(c.Face, (c.Cx + .5) * cellSize, (c.Cy + .5) * cellSize);
                    var hub = hubs.MinBy(h => (h.X - x) * (h.X - x) + (h.Y - y) * (h.Y - y) + (h.Z - z) * (h.Z - z))!;
                    var dist = Math.Sqrt((hub.X - x) * (hub.X - x) + (hub.Y - y) * (hub.Y - y) + (hub.Z - z) * (hub.Z - z));
                    return (c, x, y, z, hub, dist);
                })
                .OrderBy(e => e.dist).Take(5);
            foreach (var (c, x, y, z, hub, dist) in tests)
            {
                Console.WriteLine($"   B seule : {x / 1000:F4} / {y / 1000:F4} / {z / 1000:F4} km, {dist / 1000:F2} km de {hub.DisplayName}, " +
                                  $"premier niveau {c.Level} (cellule {c.Face}, {c.Cx}, {c.Cy})");
            }
        }

        // cellule de la glacosite vue en jeu (distribution 15 gagnante à 3,0 m)
        var (gf, gu, gv) = ToFace(-199379.5, -552958.5, 809052.8, radius);
        var glac = draws.First(d => d.Index == 15);
        var near = PlanetCellDraw.Winners(glac.Index, glac.Threshold, radius)
            .Select(c => (c, dist: Math.Sqrt(Math.Pow((c.Cx + .5) * cellSize - gu, 2) + Math.Pow((c.Cy + .5) * cellSize - gv, 2))))
            .MinBy(e => e.dist);
        var cu = (near.c.Cx + .5) * cellSize;
        var cv = (near.c.Cy + .5) * cellSize;
        Console.WriteLine($"Glacosite vue : cellule gagnante à {near.dist:F1} m ; A {LooseAt(gf, levelA, cu, cv)} ; niveaux retenus : " +
                          string.Join(", ", Enumerable.Range(levelMin, levelMax - levelMin + 1).Where(l => LooseAt(gf, l, cu, cv))));
        Console.WriteLine($"Durée : {sw.Elapsed.TotalSeconds:F1} s ; {cache.Count} tuiles évaluées");
        return 0;
    }

    /// <summary>Face et coordonnées (u, v) d'un point du repère de la planète (inverse de <see cref="PlanetTerrain.CubeToSphere"/>).</summary>
    private static (int Face, double U, double V) ToFace(double x, double y, double z, double radius)
    {
        double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
        if (ax >= ay && ax >= az)
        {
            return (x >= 0 ? 0 : 1, y / ax * radius, z / ax * radius);
        }
        if (ay >= az)
        {
            return (y >= 0 ? 2 : 3, x / ay * radius, z / ay * radius);
        }
        return (z >= 0 ? 4 : 5, x / az * radius, y / az * radius);
    }
    private static int CompareThresholds(string path, IReadOnlyList<PlanetDistributionDraw> draws)
    {
        var rows = ReadCsv(path);
        var bad = 0;
        Console.WriteLine($"Seuils : {draws.Count} distributions");
        foreach (var r in rows)
        {
            var i = int.Parse(r["index"], CultureInfo.InvariantCulture);
            var expected = Num(r["seuil"]);
            var d = draws[i];
            var rel = Math.Abs(d.Threshold - expected) / expected;
            var exact = d.Threshold == expected;
            bad += rel > 1e-14 ? 1 : 0;
            Console.WriteLine($"  {(exact ? "ok " : rel <= 1e-14 ? "≈  " : "ÉCART")} {i,2} {d.Distribution.DistType,-9} {d.Distribution.Name,-44} " +
                              $"p = {d.Threshold.ToString("R", CultureInfo.InvariantCulture)} (réf. {r["seuil"]}, écart relatif {rel:E1})");
        }
        return bad;
    }
    private static double Sq(double x) => x * x;

    private static double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static List<Dictionary<string, string>> ReadCsv(string path)
    {
        var lines = File.ReadAllLines(path);
        var head = lines[0].Split(';');
        return lines.Skip(1).Where(l => l.Length > 0).Select(l =>
        {
            var f = l.Split(';');
            return head.Select((h, i) => (h, v: i < f.Length ? f[i] : "")).ToDictionary(x => x.h, x => x.v);
        }).ToList();
    }
}
