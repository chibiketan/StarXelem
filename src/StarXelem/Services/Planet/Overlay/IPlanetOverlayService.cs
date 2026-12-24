using StarXelem.Services.Scan;

namespace StarXelem.Services.Planet.Overlay;

/// <summary>
/// Overlay de guidage de la carte de Nyx I : s'ouvre et se ferme par un déclencheur global (Alt+F7 par défaut, ou un bouton de joystick) ou
/// par le bouton de l'écran carte. L'écoute de <c>/showlocation</c> et la télémétrie vivent avec lui.
/// </summary>
public interface IPlanetOverlayService
{
    bool IsOpen { get; }

    /// <summary>L'overlay s'est ouvert ou fermé (fil de l'interface).</summary>
    event EventHandler? IsOpenChanged;

    ScanTriggerStatus TriggerStatus { get; }

    /// <summary>Raison pour laquelle Windows a refusé le déclencheur enregistré, ou <c>null</c>.</summary>
    string? TriggerError { get; }

    /// <summary>Le déclencheur a changé d'état (fil quelconque).</summary>
    event EventHandler? TriggerStatusChanged;

    /// <summary>Installe le déclencheur enregistré.</summary>
    Task StartAsync();

    /// <summary>Enregistre et installe un déclencheur.</summary>
    Task<(bool Success, string? Error)> ApplySettingsAsync(ScanTriggerSettings settings);

    /// <summary>Suspend le déclencheur pendant la saisie d'un autre dans Paramètres.</summary>
    void PauseTriggers();

    void ResumeTriggers();

    /// <summary>Ouvre l'overlay, ou le ferme.</summary>
    void Toggle();

    /// <summary>Ferme l'overlay et libère le déclencheur (fin de l'application).</summary>
    void Shutdown();
}

/// <summary>Implémentation inerte utilisée en mode design.</summary>
public sealed class DesignPlanetOverlayService : IPlanetOverlayService
{
    public bool IsOpen => false;

    public event EventHandler? IsOpenChanged { add { } remove { } }

    public ScanTriggerStatus TriggerStatus => ScanTriggerStatus.Disabled;

    public string? TriggerError => null;

    public event EventHandler? TriggerStatusChanged { add { } remove { } }

    public Task StartAsync() => Task.CompletedTask;

    public Task<(bool Success, string? Error)> ApplySettingsAsync(ScanTriggerSettings settings) => Task.FromResult((true, (string?)null));

    public void PauseTriggers()
    {
    }

    public void ResumeTriggers()
    {
    }

    public void Toggle()
    {
    }

    public void Shutdown()
    {
    }
}
