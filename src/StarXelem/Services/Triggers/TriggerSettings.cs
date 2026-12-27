using System.Text;
using Avalonia.Input;

namespace StarXelem.Services.Triggers;

/// <summary>
/// Déclencheur global (scan de signature ou overlay de la carte) : une combinaison clavier <b>ou</b> un bouton de joystick, jamais les deux.
/// Les paramètres clavier existants sont conservés tels quels ; l'absence de clé <c>ScanTriggerKind</c> en
/// registre équivaut à <see cref="TriggerKind.Keyboard"/> (aucune migration nécessaire).
/// </summary>
public sealed record TriggerSettings(bool Enabled, TriggerKind Kind, Key Key, KeyModifiers Modifiers, JoystickBinding? Joystick)
{
    public static TriggerSettings Default => new(true, TriggerKind.Keyboard, Key.F9, KeyModifiers.Control, null);

    /// <summary>Overlay de la carte de Nyx I : Alt+F7 (Alt+F9 est pris par l'overlay NVIDIA).</summary>
    public static TriggerSettings MapOverlayDefault => Default with { Key = Key.F7, Modifiers = KeyModifiers.Alt };

    /// <summary>Les deux déclencheurs sont actifs et répondent à la même combinaison ou au même bouton.</summary>
    public bool ConflictsWith(TriggerSettings other) =>
        Enabled && other.Enabled && Kind == other.Kind
        && (Kind == TriggerKind.Joystick
            ? Joystick is { } a && other.Joystick is { } b && a.InstanceGuid == b.InstanceGuid && a.Button == b.Button
            : Key == other.Key && Modifiers == other.Modifiers);

    public string ToDisplayString()
    {
        if (Kind == TriggerKind.Joystick)
        {
            return Joystick?.ToDisplayString() ?? "(aucun bouton)";
        }

        var sb = new StringBuilder();
        if (Modifiers.HasFlag(KeyModifiers.Control)) sb.Append("Ctrl + ");
        if (Modifiers.HasFlag(KeyModifiers.Alt)) sb.Append("Alt + ");
        if (Modifiers.HasFlag(KeyModifiers.Shift)) sb.Append("Shift + ");
        sb.Append(Key);
        return sb.ToString();
    }

    public static async Task<TriggerSettings> LoadAsync(ISettingsService settings, TriggerSettingKeys? keys = null, TriggerSettings? fallback = null)
    {
        keys ??= TriggerSettingKeys.Scan;
        fallback ??= Default;
        try
        {
            var enabledRaw = await settings.GetAsync(keys.Enabled).ConfigureAwait(false);
            var keyRaw = await settings.GetAsync(keys.Key).ConfigureAwait(false);
            var modifiersRaw = await settings.GetAsync(keys.Modifiers).ConfigureAwait(false);
            var kindRaw = await settings.GetAsync(keys.Kind).ConfigureAwait(false);
            var guidRaw = await settings.GetAsync(keys.JoystickInstanceGuid).ConfigureAwait(false);
            var productRaw = await settings.GetAsync(keys.JoystickProductName).ConfigureAwait(false);
            var buttonRaw = await settings.GetAsync(keys.JoystickButton).ConfigureAwait(false);

            var enabled = enabledRaw == null || bool.Parse(enabledRaw);
            var key = !string.IsNullOrEmpty(keyRaw) && Enum.TryParse<Key>(keyRaw, out var parsedKey) ? parsedKey : fallback.Key;
            var modifiers = !string.IsNullOrEmpty(modifiersRaw) && Enum.TryParse<KeyModifiers>(modifiersRaw, out var parsedModifiers) ? parsedModifiers : fallback.Modifiers;
            var kind = !string.IsNullOrEmpty(kindRaw) && Enum.TryParse<TriggerKind>(kindRaw, out var parsedKind) ? parsedKind : TriggerKind.Keyboard;

            JoystickBinding? joystick = null;
            if (Guid.TryParse(guidRaw, out var guid) && int.TryParse(buttonRaw, out var button) && button >= 0)
            {
                joystick = new JoystickBinding(guid, productRaw ?? "Joystick", button);
            }

            if (kind == TriggerKind.Joystick && joystick == null)
            {
                kind = TriggerKind.Keyboard;
            }

            return new TriggerSettings(enabled, kind, key, modifiers, joystick);
        }
        catch
        {
            return fallback;
        }
    }

    public async Task SaveAsync(ISettingsService settings, TriggerSettingKeys? keys = null)
    {
        keys ??= TriggerSettingKeys.Scan;
        await settings.SetAsync(keys.Enabled, Enabled.ToString()).ConfigureAwait(false);
        await settings.SetAsync(keys.Key, Key.ToString()).ConfigureAwait(false);
        await settings.SetAsync(keys.Modifiers, Modifiers.ToString()).ConfigureAwait(false);
        await settings.SetAsync(keys.Kind, Kind.ToString()).ConfigureAwait(false);

        if (Joystick != null)
        {
            await settings.SetAsync(keys.JoystickInstanceGuid, Joystick.InstanceGuid.ToString()).ConfigureAwait(false);
            await settings.SetAsync(keys.JoystickProductName, Joystick.ProductName).ConfigureAwait(false);
            await settings.SetAsync(keys.JoystickButton, Joystick.Button.ToString()).ConfigureAwait(false);
        }
        else
        {
            await settings.ClearAsync(keys.JoystickInstanceGuid).ConfigureAwait(false);
            await settings.ClearAsync(keys.JoystickProductName).ConfigureAwait(false);
            await settings.ClearAsync(keys.JoystickButton).ConfigureAwait(false);
        }
    }
}
