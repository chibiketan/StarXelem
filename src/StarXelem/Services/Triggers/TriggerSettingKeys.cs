namespace StarXelem.Services.Triggers;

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
