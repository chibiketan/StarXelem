using System.Numerics;

namespace StarXelem.Services.Planet;

/// <summary>Confiance des amas : le placement est refait avec de petites erreurs sur le terrain.</summary>
public sealed partial class PlanetRockPlacement
{
    /// <summary>Tirage de la cellule, rapporté à son seuil, sous lequel la confiance peut être forte.</summary>
    private const double StrongMaxDrawRatio = .983;

    /// <summary>Bits des variantes d'affleurement, de sol et de pente : les 7 premières de <see cref="PlanetRockVariant.Sensitivity"/>.</summary>
    private const uint MediumConfidenceVariants = 0x7f;

    /// <summary>Nombre de ces 7 variantes où l'amas doit rester pour une confiance moyenne.</summary>
    private const int MediumMinVariants = 5;

    /// <summary>
    /// Confiance de chaque cellule qui porte au moins un rocher sans la règle : le calcul est refait pour les 9 variantes de
    /// <see cref="PlanetRockVariant.Sensitivity"/>, sans la règle de la roche nue.
    /// </summary>
    public Dictionary<(byte Face, int Cx, int Cy), PlanetRockConfidence> Confidence(PlanetDistributionDraw draw, IEnumerable<PlanetWinningCell> cells,
        IEnumerable<PlanetRock> reference, CancellationToken cancellationToken = default)
    {
        // seules les cellules qui portent un rocher dans le calcul de référence sont classées : les variantes n'ont pas à parcourir les autres
        var ratios = new Dictionary<(byte, int, int), double>();
        foreach (var r in reference.Where(r => r.WithoutRule))
        {
            ratios.TryAdd((r.Face, r.Cx, r.Cy), r.DrawRatio);
        }
        var own = cells.Where(c => c.Distribution == draw.Index && ratios.ContainsKey((c.Face, c.Cx, c.Cy))).ToArray();
        var contexts = PlanetRockVariant.Sensitivity.Select(v => CreateContext(draw, v, bareRock: false)).ToArray();
        // par cellule, un bit par variante où elle porte encore un rocher
        var present = new int[own.Length];
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = MaxParallelism };
        Parallel.For(0, own.Length, options, () => new Scratch(), (i, _, scratch) =>
        {
            for (var v = 0; v < contexts.Length; v++)
            {
                if (contexts[v] is { } ctx && FindRocks(ctx, own[i], scratch, stopAtFirst: true, out var _))
                {
                    present[i] |= 1 << v;
                }
            }
            return scratch;
        }, _ => { });

        var result = new Dictionary<(byte, int, int), PlanetRockConfidence>(own.Length);
        for (var i = 0; i < own.Length; i++)
        {
            var key = (own[i].Face, own[i].Cx, own[i].Cy);
            var terrainVariants = BitOperations.PopCount((uint)present[i] & MediumConfidenceVariants);
            var all = present[i] == (1 << contexts.Length) - 1;
            result[key] = all && ratios[key] < StrongMaxDrawRatio ? PlanetRockConfidence.Strong : terrainVariants >= MediumMinVariants ? PlanetRockConfidence.Medium : PlanetRockConfidence.Weak;
        }
        return result;
    }
}
