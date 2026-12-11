using System.Diagnostics;
using System.Globalization;
using StarBreaker.Common;
using StarBreaker.DataCore;
using StarBreaker.P4k;
using StarXelem.Services.Mining;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Sonde : relève les fournisseurs de ressources récoltables (preset hpp_*) des systèmes, avec leur position absolue et le lieu
/// de la carte stellaire le plus proche, par le même parcours que la reconstruction de la base (<see cref="HarvestableProviderScanner"/>).
/// Lit le P4K et le DataCore brut, sans les types générés de StarBreaker : fonctionne aussi sur une version plus récente que StarBreaker.
/// --probe-harvest=stanton[,pyro,nyx] [--maxdepth=n]
/// </summary>
internal static class HarvestableLocationProbe
{
    public static void Run(string p4kPath, string[] args)
    {
        var systems = args.First(a => a.StartsWith("--probe-harvest=", StringComparison.Ordinal))["--probe-harvest=".Length..].Split(',');
        var maxDepthArg = args.FirstOrDefault(a => a.StartsWith("--maxdepth=", StringComparison.Ordinal));
        var maxDepth = maxDepthArg is null ? int.MaxValue : int.Parse(maxDepthArg["--maxdepth=".Length..], CultureInfo.InvariantCulture);
        var sw = Stopwatch.StartNew();
        var p4k = P4kFile.FromFile(p4kPath, new Progress<double>());

        // DataCore brut (sans les types générés) : seuls les noms des enregistrements sont utiles ici
        var dcbEntry = p4k.Entries.First(e => e.Name.Equals("Data\\Game2.dcb", StringComparison.OrdinalIgnoreCase));
        DataCoreDatabase dcb;
        using (var dcbStream = p4k.OpenStream(dcbEntry))
        using (var dcbCopy = new MemoryStream())
        {
            dcbStream.CopyTo(dcbCopy);
            dcbCopy.Position = 0;
            dcb = new DataCoreDatabase(dcbCopy);
        }
        Console.WriteLine($"P4K et DataCore lus en {sw.ElapsedMilliseconds} ms");

        var names = new Dictionary<string, string>();
        string NameOf(string? guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return "";
            }
            if (!names.TryGetValue(guid, out var name))
            {
                try
                {
                    name = dcb.GetRecord(new CigGuid(guid)).GetName(dcb);
                }
                catch (Exception)
                {
                    name = "?" + guid;
                }
                names[guid] = name;
            }
            return name;
        }

        var (providers, stats) = HarvestableProviderScanner.Scan(p4k, systems, maxDepth);
        foreach (var p in providers)
        {
            var starMapChain = string.Join(" › ", p.StarMapChain.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(NameOf));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{p.ContainerPath} | lieu={NameOf(p.StarMapRecordId)} | chaîne={starMapChain} | {p.EntityName} | preset={NameOf(p.PresetId)} | pos={p.X:0},{p.Y:0},{p.Z:0}"));
        }
        Console.WriteLine($"{providers.Count} fournisseurs ; {stats.SocpakOpened} socpak ouverts sur {stats.SocpakIndexed} "
                          + $"({stats.OpenedBytes / 1024 / 1024} Mo) en {sw.Elapsed.TotalSeconds:0.0} s");
    }
}
