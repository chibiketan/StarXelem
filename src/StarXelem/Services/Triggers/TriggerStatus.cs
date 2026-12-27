namespace StarXelem.Services.Triggers;

/// <summary>État d'un déclencheur.</summary>
public enum TriggerStatus
{
    /// <summary>Le service n'est pas concerné par les paramètres courants (désactivé ou autre type de déclencheur).</summary>
    Disabled,
    Active,
    /// <summary>Joystick configuré mais non branché : le déclencheur devient actif automatiquement au branchement.</summary>
    DeviceNotConnected,
    Error,
}
