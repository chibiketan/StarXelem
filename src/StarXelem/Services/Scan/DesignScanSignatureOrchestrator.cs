using StarXelem.Services.Triggers;
namespace StarXelem.Services.Scan;

/// <summary>Implémentation inerte utilisée en mode design (Avalonia <c>Design.IsDesignMode</c>).</summary>
public class DesignScanSignatureOrchestrator : IScanSignatureOrchestrator
{
    public string? LastError => null;
    public TriggerStatus TriggerStatus => TriggerStatus.Active;
    public event EventHandler? TriggerStatusChanged { add { } remove { } }

    public Task StartAsync() => Task.CompletedTask;

    public Task<(bool Success, string? Error)> ApplySettingsAsync(TriggerSettings settings)
        => Task.FromResult<(bool, string?)>((true, null));

    public Task RunOnceAsync() => Task.CompletedTask;

    public void StopTriggers() { }
    public void PauseTriggers() { }
    public void ResumeTriggers() { }
}
