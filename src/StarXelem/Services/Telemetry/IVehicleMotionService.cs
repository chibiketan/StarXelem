namespace StarXelem.Services.Telemetry;

/// <summary>Mouvement du vaisseau dans une trame de télémétrie.</summary>
/// <param name="HasVehicle">Faux quand le joueur n'est pas aux commandes d'un véhicule.</param>
/// <param name="Speed">Vitesse totale, montée ou descente comprise, en m/s ; nulle si le jeu ne la donne pas.</param>
/// <param name="VerticalSpeed">Vitesse de montée (positive) ou de descente (négative), en m/s.</param>
/// <param name="Heading">Cap du nez, de 0 à 360° : le jeu ne donne pas la direction du déplacement.</param>
/// <param name="IsQuantumTravel">Vrai pendant un voyage quantique.</param>
public readonly record struct VehicleMotionSample(bool HasVehicle, double? Speed, double? VerticalSpeed, double? Heading, bool IsQuantumTravel);

/// <summary>Cap et vitesse du vaisseau du joueur, lus dans la télémétrie locale du jeu quand elle est active.</summary>
public interface IVehicleMotionService : IDisposable
{
    /// <summary>Dernier cap reçu, de 0 à 360° ; <c>null</c> sans télémétrie, hors d'un véhicule ou si plus rien n'arrive.</summary>
    double? Heading { get; }

    /// <summary>Nouvelle trame (levé sur le fil de lecture).</summary>
    event EventHandler<VehicleMotionSample>? SampleReceived;

    /// <summary>Se connecte en tâche de fond, et réessaie tant que <see cref="Stop"/> n'est pas appelé.</summary>
    void Start();

    /// <summary>Coupe la connexion.</summary>
    void Stop();
}
