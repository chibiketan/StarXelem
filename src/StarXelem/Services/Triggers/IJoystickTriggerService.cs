namespace StarXelem.Services.Triggers;

/// <summary>Déclencheur par bouton de joystick/HOTAS (DirectInput, lecture en arrière-plan).</summary>
public interface IJoystickTriggerService : ITriggerService
{
    /// <summary>
    /// Attend la prochaine pression d'un bouton sur n'importe quel joystick branché (sert à la saisie dans les
    /// Paramètres). Retourne null si annulé ou si aucun joystick n'est disponible.
    /// </summary>
    Task<JoystickBinding?> CaptureNextButtonAsync(CancellationToken cancellationToken);
}
