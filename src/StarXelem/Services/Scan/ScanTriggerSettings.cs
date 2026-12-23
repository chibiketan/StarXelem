using System.Text;
using Avalonia.Input;

namespace StarXelem.Services.Scan;

public enum ScanTriggerKind
{
    Keyboard,
    Joystick,
}

/// <summary>Bouton d'un joystick/HOTAS identifié par l'instance DirectInput de l'appareil (stable sur une machine donnée).</summary>
public sealed record JoystickBinding(Guid InstanceGuid, string ProductName, int Button)
{
    public string ToDisplayString() => $"🕹 {ProductName} — Bouton {Button + 1}";
}

/// <summary>Noms des réglages d'un déclencheur : le scan de signature et l'overlay de la carte ont chacun le leur.</summary>
public sealed record TriggerSettingKeys(string Prefix)
{
    public static TriggerSettingKeys Scan { get; } = new("Scan");

    public static TriggerSettingKeys MapOverlay { get; } = new("MapOverlay");

    public string Enabled => Prefix + "HotkeyEnabled";
    public string Key => Prefix + "HotkeyKey";
    public string Modifiers => Prefix + "HotkeyModifiers";
    public string Kind => Prefix + "TriggerKind";
    public string JoystickInstanceGuid => Prefix + "JoystickInstanceGuid";
    public string JoystickProductName => Prefix + "JoystickProductName";
    public string JoystickButton => Prefix + "JoystickButton";
}

/// <summary>
/// Déclencheur global (scan de signature ou overlay de la carte) : une combinaison clavier <b>ou</b> un bouton de joystick, jamais les deux.
/// Les paramètres clavier existants sont conservés tels quels ; l'absence de clé <c>ScanTriggerKind</c> en
/// registre équivaut à <see cref="ScanTriggerKind.Keyboard"/> (aucune migration nécessaire).
/// </summary>
public sealed record ScanTriggerSettings(bool Enabled, ScanTriggerKind Kind, Key Key, KeyModifiers Modifiers, JoystickBinding? Joystick)
{
    public static ScanTriggerSettings Default => new(true, ScanTriggerKind.Keyboard, Key.F9, KeyModifiers.Control, null);

    /// <summary>Overlay de la carte de Nyx I : Alt+F7 (Alt+F9 est pris par l'overlay NVIDIA).</summary>
    public static ScanTriggerSettings MapOverlayDefault => Default with { Key = Key.F7, Modifiers = KeyModifiers.Alt };

    /// <summary>Les deux déclencheurs sont actifs et répondent à la même combinaison ou au même bouton.</summary>
    public bool ConflictsWith(ScanTriggerSettings other) =>
        Enabled && other.Enabled && Kind == other.Kind
        && (Kind == ScanTriggerKind.Joystick
            ? Joystick is { } a && other.Joystick is { } b && a.InstanceGuid == b.InstanceGuid && a.Button == b.Button
            : Key == other.Key && Modifiers == other.Modifiers);

    public string ToDisplayString()
    {
        if (Kind == ScanTriggerKind.Joystick)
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

    public static async Task<ScanTriggerSettings> LoadAsync(ISettingsService settings, TriggerSettingKeys? keys = null, ScanTriggerSettings? fallback = null)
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
            var kind = !string.IsNullOrEmpty(kindRaw) && Enum.TryParse<ScanTriggerKind>(kindRaw, out var parsedKind) ? parsedKind : ScanTriggerKind.Keyboard;

            JoystickBinding? joystick = null;
            if (Guid.TryParse(guidRaw, out var guid) && int.TryParse(buttonRaw, out var button) && button >= 0)
            {
                joystick = new JoystickBinding(guid, productRaw ?? "Joystick", button);
            }

            if (kind == ScanTriggerKind.Joystick && joystick == null)
            {
                kind = ScanTriggerKind.Keyboard;
            }

            return new ScanTriggerSettings(enabled, kind, key, modifiers, joystick);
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
