using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Triggers;

/// <summary>
/// Déclencheur d'une fonction (scan de signature, overlay de la carte) : une combinaison clavier ou un bouton de joystick, relu et enregistré
/// dans les réglages. Les paramètres sont appliqués aux deux sources, et celle qui n'est pas concernée se désactive : une seule est active à la fois.
/// </summary>
public sealed class GlobalTrigger
{
    private readonly ITriggerService _hotkey;
    private readonly ITriggerService _joystick;
    private readonly ISettingsService _settings;
    private readonly TriggerSettingKeys _keys;
    private readonly TriggerSettings _fallback;
    private readonly ILogger _logger;
    private TriggerSettings? _applied;

    /// <param name="keys">Noms des réglages de ce déclencheur.</param>
    /// <param name="fallback">Déclencheur utilisé tant que rien n'est enregistré.</param>
    public GlobalTrigger(IGlobalHotkeyService hotkey, IJoystickTriggerService joystick, ISettingsService settings, TriggerSettingKeys keys, TriggerSettings fallback,
        ILogger logger)
    {
        _hotkey = hotkey;
        _joystick = joystick;
        _settings = settings;
        _keys = keys;
        _fallback = fallback;
        _logger = logger;
        foreach (var source in new[] { _hotkey, _joystick })
        {
            source.Triggered += (_, _) => Triggered?.Invoke(this, EventArgs.Empty);
            source.StatusChanged += (_, _) =>
            {
                if (ReferenceEquals(source, ActiveSource))
                {
                    StatusChanged?.Invoke(this, EventArgs.Empty);
                }
            };
        }
    }

    /// <summary>La combinaison ou le bouton vient d'être pressé (fil quelconque).</summary>
    public event EventHandler? Triggered;

    /// <summary>Le déclencheur a changé d'état ou de paramètres (fil quelconque).</summary>
    public event EventHandler? StatusChanged;

    /// <summary>État de la source choisie dans les paramètres.</summary>
    public TriggerStatus Status => ActiveSource.Status;

    /// <summary>Raison pour laquelle le dernier déclencheur appliqué a été refusé, ou <c>null</c>.</summary>
    public string? Error { get; private set; }

    private ITriggerService ActiveSource => _applied?.Kind == TriggerKind.Joystick ? _joystick : _hotkey;

    /// <summary>Installe le déclencheur enregistré.</summary>
    public async Task StartAsync()
    {
        var settings = await TriggerSettings.LoadAsync(_settings, _keys, _fallback).ConfigureAwait(false);
        if (!Apply(settings))
        {
            _logger.LogWarning("Impossible d'installer le déclencheur au démarrage : {Error}", Error);
        }
    }

    /// <summary>Enregistre et installe un déclencheur.</summary>
    public async Task<(bool Success, string? Error)> ApplySettingsAsync(TriggerSettings settings)
    {
        await settings.SaveAsync(_settings, _keys).ConfigureAwait(false);
        return (Apply(settings), Error);
    }

    /// <summary>
    /// Suspend le déclencheur, par exemple pendant la saisie d'un autre dans Paramètres : sinon la combinaison en service serait
    /// interceptée par Windows et n'arriverait jamais au champ de saisie.
    /// </summary>
    public void Stop()
    {
        _hotkey.Stop();
        _joystick.Stop();
    }

    /// <summary>Réinstalle le dernier déclencheur appliqué, sans le relire ni l'enregistrer.</summary>
    public void Resume()
    {
        if (_applied is { } settings)
        {
            Apply(settings);
        }
    }

    private bool Apply(TriggerSettings settings)
    {
        _applied = settings;
        var hotkeyOk = _hotkey.TryApply(settings, out var hotkeyError);
        var joystickOk = _joystick.TryApply(settings, out var joystickError);
        Error = hotkeyError ?? joystickError;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        return hotkeyOk && joystickOk;
    }
}
