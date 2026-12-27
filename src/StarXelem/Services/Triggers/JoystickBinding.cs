namespace StarXelem.Services.Triggers;

/// <summary>Bouton d'un joystick/HOTAS identifié par l'instance DirectInput de l'appareil (stable sur une machine donnée).</summary>
public sealed record JoystickBinding(Guid InstanceGuid, string ProductName, int Button)
{
    public string ToDisplayString() => $"🕹 {ProductName} — Bouton {Button + 1}";
}
