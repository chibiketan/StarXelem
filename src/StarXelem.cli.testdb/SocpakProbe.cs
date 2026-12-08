using System.Text;
using StarBreaker.CryXmlB;
using StarBreaker.Extraction;
using StarBreaker.P4k;
using StarXelem.Services;

namespace StarXelem.Cli.TestDb;

/// <summary>
/// Sonde : explore le contenu des conteneurs d'objets (.socpak, présentés comme des dossiers par StarBreaker) pour trouver où sont posés
/// les presets de minage (hpp_*).
/// --probe-socpak=ext:motif[,motif…]  : cherche les motifs dans les fichiers d'extension « ext » (ex. entxml:Harvestable)
/// --dump=n                           : écrit les n premiers fichiers trouvés dans le dossier courant
/// </summary>
internal static class SocpakProbe
{
    public static void Run(IP4kService p4kService, string[] args)
    {
        var spec = args.First(a => a.StartsWith("--probe-socpak", StringComparison.Ordinal)).Split('=', 2).ElementAtOrDefault(1) ?? "entxml:Harvestable";
        var dumpArg = args.FirstOrDefault(a => a.StartsWith("--dump=", StringComparison.Ordinal));
        var dump = dumpArg is null ? 0 : int.Parse(dumpArg["--dump=".Length..]);
        var ext = "." + spec.Split(':')[0];
        var needles = spec.Split(':', 2)[1].Split(',');

        var pathFilter = args.FirstOrDefault(a => a.StartsWith("--path=", StringComparison.Ordinal))?["--path=".Length..];
        var files = p4kService.P4KFileSystem.CollectAllFiles().OfType<P4kFileNode>()
            .Where(f => f.RelativeOutputPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            .Where(f => pathFilter is null || f.RelativeOutputPath.Contains(pathFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"{files.Count} fichiers {ext}");
        foreach (var f in files.Take(3))
        {
            Console.WriteLine($"  ex : {f.RelativeOutputPath} | entrée={f.P4KEntry.Name}");
        }

        var hitCount = 0;
        foreach (var file in files)
        {
            byte[] bytes;
            using (var s = file.Open())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                bytes = m.ToArray();
            }

            var found = FindStrings(bytes, needles);
            if (found.Count == 0)
            {
                continue;
            }

            hitCount++;
            if (hitCount <= 60)
            {
                Console.WriteLine($"  {file.RelativeOutputPath} ({bytes.Length} o) : {string.Join(" | ", found.Take(6))}");
            }

            if (hitCount <= dump)
            {
                var outName = file.RelativeOutputPath.Replace('/', '_').Replace(Path.DirectorySeparatorChar, '_');
                File.WriteAllBytes(outName, bytes);
            }
        }
        Console.WriteLine($"{hitCount} fichiers contiennent {string.Join(" ou ", needles)}");
    }

    /// <summary>
    /// --probe-socxml --path=motif [--max=n] : liste les fichiers dont le chemin contient le motif et convertit en XML lisible les
    /// blocs CryXmlB qu'ils contiennent (fichier entier, ou blocs imbriqués d'un .soc), écrits dans le dossier courant.
    /// </summary>
    public static void DumpXml(IP4kService p4kService, string[] args)
    {
        var pathFilter = args.First(a => a.StartsWith("--path=", StringComparison.Ordinal))["--path=".Length..];
        var maxArg = args.FirstOrDefault(a => a.StartsWith("--max=", StringComparison.Ordinal));
        var max = maxArg is null ? 30 : int.Parse(maxArg["--max=".Length..]);
        var excludeFilter = args.FirstOrDefault(a => a.StartsWith("--exclude=", StringComparison.Ordinal))?["--exclude=".Length..];
        var files = p4kService.P4KFileSystem.CollectAllFiles().OfType<P4kFileNode>()
            .Where(f => f.RelativeOutputPath.Contains(pathFilter, StringComparison.OrdinalIgnoreCase))
            .Where(f => excludeFilter is null || !excludeFilter.Split(',').Any(x => f.RelativeOutputPath.Contains(x, StringComparison.OrdinalIgnoreCase))).ToList();
        Console.WriteLine($"{files.Count} fichiers contiennent « {pathFilter} »");
        foreach (var file in files.Take(max))
        {
            byte[] bytes;
            using (var s = file.Open())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                bytes = m.ToArray();
            }

            var magic = Encoding.ASCII.GetBytes("CryXmlB");
            var count = 0;
            for (var i = bytes.AsSpan().IndexOf(magic); i >= 0;)
            {
                using var ms = new MemoryStream(bytes, i, bytes.Length - i);
                if (CryXml.TryOpen(ms, out var xml))
                {
                    var outName = file.RelativeOutputPath.Replace(Path.DirectorySeparatorChar, '_').Replace('/', '_') + (count == 0 ? "" : "." + count) + ".xml";
                    File.WriteAllText(outName, xml.ToXml().ToString());
                    count++;
                }
                var next = bytes.AsSpan(i + 1).IndexOf(magic);
                i = next < 0 ? -1 : i + 1 + next;
            }
            if (count == 0 && file.RelativeOutputPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllBytes(file.RelativeOutputPath.Replace(Path.DirectorySeparatorChar, '_').Replace('/', '_') + ".raw.xml", bytes);
            }
            Console.WriteLine($"  {file.RelativeOutputPath} ({bytes.Length} o) : {count} bloc(s) CryXmlB");
        }
    }

    /// <summary>
    /// --probe-socpaklist=motif [--open=motif2] : liste les entrées .socpak du p4k (vrais chemins) dont le chemin contient « motif » ;
    /// ouvre celles qui contiennent aussi « motif2 » (p4k imbriqué), liste leurs fichiers et écrit leurs XML dans le dossier courant.
    /// </summary>
    public static void ListSocpaks(string p4kPath, string[] args)
    {
        var filter = args.First(a => a.StartsWith("--probe-socpaklist=", StringComparison.Ordinal))["--probe-socpaklist=".Length..];
        var open = args.FirstOrDefault(a => a.StartsWith("--open=", StringComparison.Ordinal))?["--open=".Length..];
        var p4k = P4kFile.FromFile(p4kPath, new Progress<double>());
        var socpaks = p4k.Entries.Where(e => e.Name.EndsWith(".socpak", StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"{socpaks.Count} .socpak au total");
        foreach (var entry in socpaks.Where(e => e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine($"  {entry.Name} ({entry.UncompressedSize / 1024} Ko)");
            if (open is null || !entry.Name.Contains(open, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var inner = P4kFile.FromP4kEntry(p4k, entry, new Progress<double>());
            foreach (var e in inner.Entries)
            {
                Console.WriteLine($"      - {e.Name} ({e.UncompressedSize} o)");
                if (!e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !e.Name.EndsWith(".soc", StringComparison.OrdinalIgnoreCase)
                    && !e.Name.EndsWith(".entxml", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var stream = inner.OpenStream(e);
                using var m = new MemoryStream();
                stream.CopyTo(m);
                var bytes = m.ToArray();
                var outName = Path.GetFileNameWithoutExtension(entry.Name) + "__" + e.Name.Replace('/', '_').Replace(Path.DirectorySeparatorChar, '_');
                var magic = Encoding.ASCII.GetBytes("CryXmlB");
                var i = bytes.AsSpan().IndexOf(magic);
                if (i >= 0)
                {
                    using var ms = new MemoryStream(bytes, i, bytes.Length - i);
                    if (CryXml.TryOpen(ms, out var xml))
                    {
                        File.WriteAllText(outName + ".xml", xml.ToXml().ToString());
                    }
                }
                else
                {
                    File.WriteAllBytes(outName, bytes);
                }
            }
        }
    }

    // Extrait les chaînes ASCII imprimables qui contiennent un des motifs.
    private static List<string> FindStrings(byte[] bytes, string[] needles)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        for (var i = 0; i <= bytes.Length; i++)
        {
            var c = i < bytes.Length ? bytes[i] : (byte)0;
            if (c >= 0x20 && c < 0x7f)
            {
                sb.Append((char)c);
                continue;
            }

            if (sb.Length >= 4)
            {
                var s = sb.ToString();
                foreach (var n in needles)
                {
                    var idx = s.IndexOf(n, StringComparison.Ordinal);
                    if (idx >= 0)
                    {
                        var start = Math.Max(0, idx - 80);
                        var piece = s.Substring(start, Math.Min(s.Length - start, 200));
                        if (!result.Contains(piece))
                        {
                            result.Add(piece);
                        }
                    }
                }
            }
            sb.Clear();
        }
        return result;
    }
}
