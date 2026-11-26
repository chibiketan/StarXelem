using System.Globalization;

namespace StarXelem.Models;

/// <summary>Formats des nombres affichés en police mono.</summary>
public static class DisplayNumber
{
    /// <summary>
    /// Culture courante, mais avec l'espace insécable (U+00A0) comme séparateur de milliers. Le français utilise l'espace fine insécable
    /// (U+202F), absente de Cascadia Mono : la police de repli diffère selon la graisse, et « 15 000,0 » s'affichait « 15000,0 » en semi-gras.
    /// </summary>
    public static NumberFormatInfo Format { get; } = CreateFormat();

    public static string N1(float value) => value.ToString("N1", Format);
    public static string N0(float value) => value.ToString("N0", Format);

    private static NumberFormatInfo CreateFormat()
    {
        var format = (NumberFormatInfo)CultureInfo.CurrentCulture.NumberFormat.Clone();
        format.NumberGroupSeparator = format.NumberGroupSeparator.Replace(' ', ' ');
        return format;
    }
}

/// <summary>Montant d'un type de dégâts, avec son libellé français (« Énergie »).</summary>
public record DamageAmount(string Name, float Value)
{
    public string ValueLabel => DisplayNumber.N1(Value);
}

/// <summary>
/// Dégâts d'une arme de vaisseau d'après sa définition du Data.p4k : montant par type pour un tir (plombs compris), cadence soutenue et dégâts
/// par seconde. Pour un rayon, les montants sont déjà par seconde et il n'y a pas de cadence.
/// </summary>
public sealed record WeaponDamageStats(
    float Physical,
    float Energy,
    float Distortion,
    float Thermal,
    float Biochemical,
    float Stun,
    float? FireRate,
    bool IsBeam)
{
    /// <summary>Nom de la propriété de craft qui multiplie les dégâts.</summary>
    public const string DamageProperty = "GPP_Weapon_Damage";

    /// <summary>Nom de la propriété de craft qui multiplie la cadence.</summary>
    public const string FireRateProperty = "GPP_Weapon_FireRate";

    /// <summary>Total des dégâts d'un tir (d'une seconde pour un rayon).</summary>
    public float Total => Physical + Energy + Distortion + Thermal + Biochemical + Stun;

    /// <summary>Dégâts par tir, ou <c>null</c> pour un rayon (pas de tir isolé).</summary>
    public float? Alpha => IsBeam ? null : Total;

    /// <summary>Dégâts par seconde en tir soutenu, ou <c>null</c> si la cadence est inconnue.</summary>
    public float? Dps => IsBeam ? Total : FireRate is > 0 ? Total * FireRate.Value / 60f : null;

    /// <summary>Types de dégâts non nuls, du plus fort au plus faible.</summary>
    public IReadOnlyList<DamageAmount> Amounts =>
        new[]
            {
                new DamageAmount("Physique", Physical),
                new DamageAmount("Énergie", Energy),
                new DamageAmount("Distorsion", Distortion),
                new DamageAmount("Thermique", Thermal),
                new DamageAmount("Biochimique", Biochemical),
                new DamageAmount("Étourdissement", Stun)
            }
            .Where(amount => amount.Value > 0)
            .OrderByDescending(amount => amount.Value)
            .ToList();

    /// <summary>Types de dégâts sur une ligne : « Énergie 63,3 · Distorsion 12,0 ».</summary>
    public string AmountsLabel => string.Join(" · ", Amounts.Select(amount => $"{amount.Name} {amount.ValueLabel}"));

    /// <summary>
    /// Statistiques d'un exemplaire crafté : les facteurs de dégâts et de cadence s'appliquent aux valeurs de base. Renvoie <c>null</c> si aucun
    /// facteur ne porte sur les dégâts ou la cadence.
    /// </summary>
    public WeaponDamageStats? WithCraftedFactors(IReadOnlyDictionary<string, float>? factors)
    {
        if (factors == null)
        {
            return null;
        }

        var hasDamage = factors.TryGetValue(DamageProperty, out var damage);
        var hasFireRate = factors.TryGetValue(FireRateProperty, out var fireRate);
        if (!hasDamage && !hasFireRate)
        {
            return null;
        }

        damage = hasDamage ? damage : 1f;
        fireRate = hasFireRate ? fireRate : 1f;
        return this with
        {
            Physical = Physical * damage,
            Energy = Energy * damage,
            Distortion = Distortion * damage,
            Thermal = Thermal * damage,
            Biochemical = Biochemical * damage,
            Stun = Stun * damage,
            FireRate = FireRate * fireRate
        };
    }
}

/// <summary>Dégâts d'une arme prêts à afficher : valeurs de base et, pour un exemplaire crafté, valeurs améliorées.</summary>
public sealed record WeaponDamageDisplay(WeaponDamageStats Base, WeaponDamageStats? Crafted)
{
    /// <summary>Valeurs à afficher en premier : améliorées si l'arme est craftée, sinon de base.</summary>
    public WeaponDamageStats Effective => Crafted ?? Base;

    public bool IsCrafted => Crafted != null;
    public bool IsBeam => Base.IsBeam;

    /// <summary>Titre du détail par type : les montants d'un rayon sont par seconde.</summary>
    public string CaptionLabel => IsBeam ? "Dégâts par seconde" : "Dégâts par tir";

    public string AlphaLabel => Format(Effective.Alpha);
    public string DpsLabel => Format(Effective.Dps);
    public string FireRateLabel => Effective.FireRate is > 0 ? $"{DisplayNumber.N0(Effective.FireRate.Value)} tirs/min" : "—";
    public string AmountsLabel => Effective.AmountsLabel;

    /// <summary>Valeurs de base, rappelées sous une valeur améliorée : « base 63,3 ».</summary>
    public string? BaseAlphaLabel => Crafted != null && Base.Alpha is { } alpha ? $"base {Format(alpha)}" : null;
    public string? BaseDpsLabel => Crafted != null && Base.Dps is { } dps ? $"base {Format(dps)}" : null;
    public string? BaseFireRateLabel => Crafted != null && Base.FireRate is > 0 ? $"base {DisplayNumber.N0(Base.FireRate.Value)}" : null;

    /// <summary>Lignes du détail : un type de dégâts par ligne, avec la valeur de base quand elle diffère.</summary>
    public IReadOnlyList<WeaponDamageLine> AmountLines => Effective.Amounts
        .Select(amount => new WeaponDamageLine(amount.Name, amount.ValueLabel,
            Crafted != null ? Base.Amounts.FirstOrDefault(baseAmount => baseAmount.Name == amount.Name)?.ValueLabel : null))
        .ToList();

    /// <summary>Infobulle du tableau des armes : détail par type, cadence et valeurs de base.</summary>
    public string Tooltip
    {
        get
        {
            var lines = new List<string>();
            lines.AddRange(AmountLines.Select(line => line.BaseLabel != null ? $"{line.Name} : {line.ValueLabel} (base {line.BaseLabel})" : $"{line.Name} : {line.ValueLabel}"));
            if (!IsBeam)
            {
                lines.Add(BaseFireRateLabel != null ? $"Cadence : {FireRateLabel} ({BaseFireRateLabel})" : $"Cadence : {FireRateLabel}");
            }

            if (IsCrafted)
            {
                lines.Add("Valeurs améliorées par le craft");
            }

            return string.Join('\n', lines);
        }
    }

    private static string Format(float? value) => value is > 0 ? DisplayNumber.N1(value.Value) : "—";
}

/// <summary>Ligne de type de dégâts du détail d'une arme.</summary>
public record WeaponDamageLine(string Name, string ValueLabel, string? BaseLabel)
{
    public bool HasBase => BaseLabel != null;
}
