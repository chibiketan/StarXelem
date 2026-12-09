namespace StarXelem.Services.Mining;

/// <summary>
/// Calculs du minage en vaisseau : résistance, instabilité, brisabilité, masse maximale et difficulté.
/// </summary>
/// <remarks>
/// Formules vérifiées dans l'exe, le DataCore et sur des captures en jeu (Documents/2026-12-08-ecran-minage-etape0-donnees.md) :
/// <list type="bullet">
/// <item>palier i : rᵢ = (pᵢ/100)^resistanceCurveFactor × résistance de l'élément ; rᵢ &gt; 0 donne R += rᵢ(1 − R), rᵢ &lt; 0 donne R += rᵢ·R ;</item>
/// <item>V = m ÷ Σ(pᵢ/100 × ρᵢ), inertes compris ; I = Σ (pᵢ/100)^instabilityCurveFactor × instabilité de l'élément × V ÷ defaultVolume ;</item>
/// <item>les modificateurs de toutes les têtes actives, de leurs modules et du gadget s'appliquent à R et à I ;</item>
/// <item>brisable si P(1 − R) &gt; decayPerMass × m ; durée = powerCapacityPerMass × m ÷ (P(1 − R) − decayPerMass × m) ÷ 60 minutes.</item>
/// </list>
/// Règle des modules actifs : sur une même tête, deux modules actifs identiques ne se cumulent pas, sauf les Surge.
/// </remarks>
public static class MiningCalculator
{
    /// <summary>Seuils du libellé, en minutes : Facile sous 2, Moyen sous 6, Difficile sous 10, Très difficile au-delà.</summary>
    public const float EasyMinutes = 2f;
    public const float MediumMinutes = 6f;
    public const float HardMinutes = 10f;

    /// <summary>Module actif dont les exemplaires s'additionnent sur une même tête.</summary>
    private const string StackingActiveModule = "Surge";

    public static MiningRockResult Compute(MiningRockSample sample, IReadOnlyList<MiningHeadSetup> heads, MiningModifier? gadget)
    {
        var globals = sample.Rock.Globals;
        var baseResistance = BaseResistance(sample);
        var baseInstability = BaseInstability(sample, out var volume);

        var rockModifiers = RockModifiers(heads, gadget).ToList();
        var resistance = Math.Clamp(Apply(baseResistance, rockModifiers, MiningStat.Resistance), 0f, 1f);
        var instability = Math.Max(0f, Apply(baseInstability, rockModifiers, MiningStat.Instability));

        var power = heads.Sum(FracturePower);
        var effective = power * (1f - resistance);
        var decay = globals.DecayPerMass * sample.Mass;
        var net = effective - decay;
        var maxMass = globals.DecayPerMass > 0 ? effective / globals.DecayPerMass : float.PositiveInfinity;

        float? minutes = net > 0 ? globals.PowerCapacityPerMass * sample.Mass / net / 60f : null;
        var difficulty = minutes switch
        {
            null => MiningDifficulty.Impossible,
            < EasyMinutes => MiningDifficulty.Easy,
            < MediumMinutes => MiningDifficulty.Medium,
            < HardMinutes => MiningDifficulty.Hard,
            _ => MiningDifficulty.VeryHard,
        };

        return new MiningRockResult(baseResistance, resistance, baseInstability, instability, volume, volume * globals.CScuPerVolume / 100f,
            power, net, maxMass, minutes, difficulty);
    }

    /// <summary>Résistance du rocher seul, palier par palier (l'ordre compte pour les résistances négatives).</summary>
    public static float BaseResistance(MiningRockSample sample)
    {
        var curve = sample.Rock.Globals.ResistanceCurveFactor;
        var r = 0f;
        for (var i = 0; i < sample.Rock.Parts.Count; i++)
        {
            var p = PercentageOf(sample, i);
            if (p <= 0)
            {
                continue;
            }
            var ri = MathF.Pow(p / 100f, curve) * sample.Rock.Parts[i].Element.Resistance;
            r += ri > 0 ? Math.Min(ri, 1f) * (1f - r) : Math.Max(ri, -1f) * r;
        }
        return Math.Clamp(r, 0f, 1f);
    }

    /// <summary>Instabilité du rocher seul ; <paramref name="volume"/> reçoit le volume du rocher.</summary>
    public static float BaseInstability(MiningRockSample sample, out float volume)
    {
        var globals = sample.Rock.Globals;
        var density = 0f;
        var sum = 0f;
        var total = 0f;
        for (var i = 0; i < sample.Rock.Parts.Count; i++)
        {
            var p = PercentageOf(sample, i);
            if (p <= 0)
            {
                continue;
            }
            var element = sample.Rock.Parts[i].Element;
            total += p;
            density += p / 100f * element.Density;
            sum += MathF.Pow(p / 100f, globals.InstabilityCurveFactor) * element.Instability;
        }
        density += Math.Max(0f, 100f - total) / 100f * globals.WasteDensity;

        volume = density > 0 ? sample.Mass / density : 0f;
        return globals.DefaultVolume > 0 ? sum * volume / globals.DefaultVolume : 0f;
    }

    /// <summary>Puissance de fracture d'une tête : base × craft × modules effectifs.</summary>
    public static float FracturePower(MiningHeadSetup head) =>
        Apply(head.Laser.FracturePower * head.CraftedPowerFactor, EffectiveModules(head).SelectMany(m => m.Modifiers), MiningStat.FracturePower);

    /// <summary>Puissance d'extraction d'une tête : base × craft × modules effectifs.</summary>
    public static float ExtractionPower(MiningHeadSetup head) =>
        Apply(head.Laser.ExtractionPower * head.CraftedPowerFactor, EffectiveModules(head).SelectMany(m => m.Modifiers), MiningStat.ExtractionPower);

    /// <summary>
    /// Masse maximale brisable : P(1 − R) ÷ decayPerMass. La résistance ne dépend pas de la masse, seule l'instabilité en dépend.
    /// </summary>
    public static float MaxMass(MiningRockSample sample, IReadOnlyList<MiningHeadSetup> heads, MiningModifier? gadget) =>
        Compute(sample with { Mass = 1f }, heads, gadget).MaxMass;

    /// <summary>
    /// Modules qui comptent sur une tête : tous les passifs ; les actifs s'ils sont enclenchés, un seul exemplaire par module sauf les Surge.
    /// </summary>
    public static IEnumerable<MiningModifier> EffectiveModules(MiningHeadSetup head)
    {
        var seenActive = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in head.Modules)
        {
            if (!module.IsActive)
            {
                yield return module;
                continue;
            }
            if (!head.ActiveModulesOn)
            {
                continue;
            }
            if (IsStackingActive(module) || seenActive.Add(module.Id))
            {
                yield return module;
            }
        }
    }

    /// <summary>Modificateurs appliqués au rocher : ceux de chaque tête active, de ses modules effectifs et du gadget.</summary>
    public static IEnumerable<MiningStatModifier> RockModifiers(IReadOnlyList<MiningHeadSetup> heads, MiningModifier? gadget)
    {
        foreach (var head in heads)
        {
            foreach (var m in head.Laser.Modifiers)
            {
                yield return m;
            }
            foreach (var m in EffectiveModules(head).SelectMany(module => module.Modifiers))
            {
                yield return m;
            }
        }
        foreach (var m in gadget?.Modifiers ?? [])
        {
            yield return m;
        }
    }

    /// <summary>Applique les modificateurs d'une statistique : produit des facteurs, puis somme des ajouts.</summary>
    public static float Apply(float value, IEnumerable<MiningStatModifier> modifiers, MiningStat stat)
    {
        var factor = 1f;
        var add = 0f;
        foreach (var m in modifiers)
        {
            if (m.Stat != stat)
            {
                continue;
            }
            if (m.IsMultiplicative)
            {
                factor *= m.Value;
            }
            else
            {
                add += m.Value;
            }
        }
        return value * factor + add;
    }

    /// <summary>
    /// Pourcentages d'une composition de référence, palier par palier. La résistance croît avec la part d'un élément de résistance positive et
    /// décroît avec celle d'un élément de résistance négative : les bornes des plages donnent donc exactement les compositions extrêmes.
    /// Le total est ramené à 100 % au plus en réduisant les derniers paliers, sans descendre sous leur minimum.
    /// </summary>
    public static IReadOnlyList<float> ReferencePercentages(MiningRock rock, MiningReferenceComposition kind)
    {
        var values = rock.Parts.Select(part =>
        {
            var middle = (part.MinPercentage + part.MaxPercentage) / 2f;
            var resistance = part.Element.Resistance;
            return kind switch
            {
                MiningReferenceComposition.MostResistant when resistance > 0 => part.MaxPercentage,
                MiningReferenceComposition.MostResistant when resistance < 0 => part.MinPercentage,
                MiningReferenceComposition.LeastResistant when resistance > 0 => part.MinPercentage,
                MiningReferenceComposition.LeastResistant when resistance < 0 => part.MaxPercentage,
                _ => middle,
            };
        }).ToArray();

        // La somme des maximums vaut 100 % dans les données ; on garde la borne par sécurité (arrondis du p4k compris).
        var excess = values.Sum() - 100f;
        for (var i = values.Length - 1; i >= 0 && excess > 0.001f; i--)
        {
            var reduction = Math.Min(excess, values[i] - rock.Parts[i].MinPercentage);
            values[i] -= reduction;
            excess -= reduction;
        }
        return values;
    }

    /// <summary>Module actif dont les exemplaires s'additionnent sur une même tête (Surge).</summary>
    public static bool IsStackingActive(MiningModifier module) =>
        module.TechnicalName.EndsWith("_" + StackingActiveModule, StringComparison.OrdinalIgnoreCase);

    private static float PercentageOf(MiningRockSample sample, int index) =>
        index < sample.Percentages.Count ? sample.Percentages[index] : 0f;
}
