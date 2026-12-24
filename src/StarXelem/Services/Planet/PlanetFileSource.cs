using StarBreaker.P4k;

namespace StarXelem.Services.Planet;

/// <summary>
/// Accès aux fichiers du p4k utiles au calcul d'une planète, par chemin normalisé (barres obliques, minuscules).
/// </summary>
/// <remarks>
/// Lit directement les entrées de l'archive brute : le système de fichiers de StarBreaker aplatit les <c>.socpak</c>,
/// et le chemin complet est plus simple à manier ici. Seules les entrées des dossiers utiles sont indexées.
/// </remarks>
public sealed class PlanetFileSource
{
    private static readonly string[] Prefixes =
    [
        "data/textures/planets/",
        "data/libs/planets/",
        "data/libs/ecosystems/",
        "data/objectcontainers/pu/system/",
    ];

    private readonly P4kFile _p4k;
    private readonly Dictionary<string, P4kEntry> _entries;

    public PlanetFileSource(P4kFile p4k)
    {
        _p4k = p4k;
        _entries = new Dictionary<string, P4kEntry>(StringComparer.Ordinal);
        foreach (var e in p4k.Entries)
        {
            var n = Normalize(e.Name);
            if (Prefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)))
            {
                _entries.TryAdd(n, e);
            }
        }
    }

    /// <summary>Chemins indexés.</summary>
    public IEnumerable<string> Paths => _entries.Keys;

    /// <summary>Normalise un chemin : barres obliques, minuscules.</summary>
    public static string Normalize(string path) => path.Replace('\\', '/').ToLowerInvariant();

    public bool Exists(string path) => _entries.ContainsKey(Normalize(path));

    /// <summary>Lit un fichier entier.</summary>
    /// <exception cref="FileNotFoundException">Le fichier n'est pas dans le p4k.</exception>
    public byte[] Read(string path)
    {
        if (!_entries.TryGetValue(Normalize(path), out var entry))
        {
            throw new FileNotFoundException($"Fichier absent du p4k : {path}", path);
        }
        return ReadEntry(_p4k, entry);
    }

    /// <summary>Premier chemin indexé qui se termine par <paramref name="suffix"/> (comparaison en minuscules), sous <paramref name="under"/>.</summary>
    public string? FindBySuffix(string suffix, string under = "")
    {
        var s = Normalize(suffix);
        var u = Normalize(under);
        return _entries.Keys.Where(k => k.StartsWith(u, StringComparison.Ordinal) && k.EndsWith(s, StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>
    /// Ouvre un <c>.socpak</c> (un p4k imbriqué) et renvoie le contenu des fichiers retenus par <paramref name="filter"/>, par chemin normalisé.
    /// Dans ces archives, le nom de l'en-tête local utilise <c>\</c> et le répertoire central <c>/</c> : on normalise les deux.
    /// </summary>
    public Dictionary<string, byte[]> ReadSocpak(string socpakPath, Func<string, bool> filter)
    {
        if (!_entries.TryGetValue(Normalize(socpakPath), out var entry))
        {
            throw new FileNotFoundException($"Socpak absent du p4k : {socpakPath}", socpakPath);
        }
        var inner = P4kFile.FromP4kEntry(_p4k, entry, new Progress<double>());
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var e in inner.Entries)
        {
            var n = Normalize(e.Name);
            if (filter(n))
            {
                result[n] = ReadEntry(inner, e);
            }
        }
        return result;
    }

    private static byte[] ReadEntry(P4kFile file, P4kEntry entry)
    {
        using var s = file.OpenStream(entry);
        using var m = new MemoryStream(checked((int)entry.UncompressedSize));
        s.CopyTo(m);
        return m.ToArray();
    }
}
