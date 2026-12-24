namespace StarXelem.Services.Mining;

/// <summary>Signature radar de base (cluster d'un seul rocher) d'un minéral, lue depuis le p4k.</summary>
/// <param name="Planet">Seule planète où cette signature s'applique (<see cref="MineralSignatureSelection.Nyx1"/>), vide pour toutes les autres.</param>
public sealed record MineralBaseSignature(string MineralKey, string MineralName, string Rarity, int BaseSignature, MiningKind Kind, string Planet = "");

/// <summary>Signature d'un rocher minable du p4k, avec le nom de son entité (ex. <c>EntityClassDefinition.MineableRock_…_v5</c>).</summary>
public sealed record MineableRockSignature(string RecordName, MineralBaseSignature Signature);

/// <summary>
/// Signatures retenues par (minéral, contexte de minage) : la première des rochers ordinaires, et celle du rocher de Nyx I (entité <c>…_v5</c>) si
/// elle est différente. Sur Nyx I, un rocher de vaisseau a une signature environ deux fois plus faible qu'ailleurs (savrilium 1 600 au lieu de 3 200).
/// </summary>
public static class MineralSignatureSelection
{
    public const string Nyx1 = "Nyx I";

    /// <summary>Fin du nom des rochers propres à Nyx I, seule planète V5 du jeu (<c>MineableRock_SurfaceLegendary_Savrilium_v5</c>).</summary>
    public const string Nyx1RockSuffix = "_v5";

    public static bool IsNyx1Rock(string recordName) => recordName.EndsWith(Nyx1RockSuffix, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<MineralBaseSignature> Select(IEnumerable<MineableRockSignature> rocks)
    {
        var result = new List<MineralBaseSignature>();
        foreach (var group in rocks.GroupBy(r => (r.Signature.MineralKey, r.Signature.Kind)))
        {
            var usual = group.FirstOrDefault(r => !IsNyx1Rock(r.RecordName))?.Signature;
            var nyx1 = group.FirstOrDefault(r => IsNyx1Rock(r.RecordName))?.Signature;
            if (usual is not null)
            {
                result.Add(usual);
            }
            if (nyx1 is not null && nyx1.BaseSignature != usual?.BaseSignature)
            {
                result.Add(nyx1 with { Planet = Nyx1 });
            }
        }
        return result;
    }
}

/// <summary>
/// Extrait, depuis les entités <c>MineableRock_*</c> du p4k déjà ouvert, la signature radar de base
/// (pour un rocher isolé) de chaque minéral minable.
/// </summary>
public interface IMineralSignatureExtractor
{
    /// <summary>Le p4k doit déjà être ouvert par l'appelant (<see cref="IP4kService.OpenP4k"/>).</summary>
    Task<IReadOnlyList<MineralBaseSignature>> ExtractAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Tous les rochers minables canoniques, sans dédoublonnage : un minéral peut en avoir plusieurs (ex. rochers V5 de Nyx I, dont la
    /// signature diffère de celle des autres planètes). <see cref="ExtractAsync"/> en retient au plus deux (<see cref="MineralSignatureSelection"/>).
    /// </summary>
    Task<IReadOnlyList<MineableRockSignature>> ExtractRocksAsync(CancellationToken cancellationToken = default);
}
