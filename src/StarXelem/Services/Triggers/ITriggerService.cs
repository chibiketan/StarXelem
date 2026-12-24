namespace StarXelem.Services.Triggers;

/// <summary>
/// Source de déclenchement (scan de signature, overlay de la carte). Chaque implémentation ne s'active que si
/// <see cref="TriggerSettings.Kind"/> la concerne, et se désactive sinon : <see cref="GlobalTrigger"/> applique
/// les mêmes paramètres à toutes les implémentations.
/// </summary>
public interface ITriggerService : IDisposable
{
    event EventHandler? Triggered;
    event EventHandler? StatusChanged;

    TriggerStatus Status { get; }

    /// <summary>(Ré)applique les paramètres. Retourne false + message si le déclencheur ne peut pas être installé.</summary>
    bool TryApply(TriggerSettings settings, out string? error);

    void Stop();
}
