using System.Diagnostics;

namespace StarXelem.Services.Planet.Map;

/// <summary>Avancement d'un calcul et temps restant : durée relative de chaque minerai, recalée sur la vitesse de ce PC.</summary>
internal sealed class PlanetComputeTracker
{
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private readonly List<string> _doneKeys = [];
    private int _total;
    private int _doneBefore;
    private double _remainingCost;
    private double _doneCost;

    /// <summary>Minerai en cours, nul pendant la préparation.</summary>
    public string? Current { get; set; }

    /// <summary>Temps écoulé depuis le lancement.</summary>
    public TimeSpan Elapsed => _stopwatch.Elapsed;

    /// <summary>Fixe ce qui reste à faire, préparation comprise.</summary>
    /// <param name="total">Minerais de la planète, déjà finis compris.</param>
    public void Begin(int total, IReadOnlyCollection<PlanetMineral> todo)
    {
        _total = total;
        _doneBefore = total - todo.Count;
        _remainingCost = PlanetMineral.PreparationCost + todo.Sum(m => m.Cost);
    }

    /// <summary>Le terrain et les cellules gagnantes sont prêts.</summary>
    public void PreparationDone() => Advance(PlanetMineral.PreparationCost);

    /// <summary>Un minerai est enregistré.</summary>
    public void MineralDone(PlanetMineral mineral)
    {
        _doneKeys.Add(mineral.Key);
        Advance(mineral.Cost);
        Current = null;
    }

    /// <summary>Avancement à afficher.</summary>
    public PlanetComputeProgress ToProgress()
    {
        var rate = _doneCost > 0 ? Elapsed.TotalSeconds / _doneCost : PlanetMineral.Estimate(1).TotalSeconds;
        return new PlanetComputeProgress(_doneBefore + _doneKeys.Count, _total, Current, Elapsed, TimeSpan.FromSeconds(Math.Max(0, _remainingCost * rate)),
            _doneKeys.ToArray());
    }

    private void Advance(double cost)
    {
        _remainingCost -= cost;
        _doneCost += cost;
    }
}
