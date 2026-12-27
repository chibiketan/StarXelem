namespace StarXelem.Services.Triggers;

/// <summary>Implémentation inerte utilisée en mode design (Avalonia <c>Design.IsDesignMode</c>).</summary>
public class DesignGlobalHotkeyService : IGlobalHotkeyService
{
    public event EventHandler? Triggered { add { } remove { } }
    public event EventHandler? StatusChanged { add { } remove { } }

    public TriggerStatus Status => TriggerStatus.Disabled;

    public bool TryApply(TriggerSettings settings, out string? error)
    {
        error = null;
        return true;
    }

    public void Stop() { }
    public void Dispose() { }
}
