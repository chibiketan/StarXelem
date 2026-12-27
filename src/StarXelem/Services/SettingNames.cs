namespace StarXelem.Services;

/// <summary>
/// Noms des réglages lus à plusieurs endroits ou par la carte de Nyx I. Un nom ne doit pas changer : la valeur enregistrée chez l'utilisateur
/// serait perdue. Ceux des déclencheurs sont dans <see cref="Triggers.TriggerSettingKeys"/>.
/// </summary>
public static class SettingNames
{
    /// <summary>Clé d'accès à Alliance Orbital.</summary>
    public const string ApiKey = "ApiKey";

    /// <summary>Version du Data.p4k lue par la base locale.</summary>
    public const string P4kVersion = "P4KVersion";

    /// <summary>Position de la fenêtre de l'overlay de la carte, en pixels de l'écran.</summary>
    public const string MapOverlayX = "MapOverlayX";

    /// <inheritdoc cref="MapOverlayX"/>
    public const string MapOverlayY = "MapOverlayY";

    /// <summary>Lecture de la position à l'écran : <c>1</c> si elle est active.</summary>
    public const string MapScreenReadEnabled = "MapScreenReadEnabled";

    /// <summary>Rythme de la lecture de la position à l'écran, en secondes.</summary>
    public const string MapScreenReadInterval = "MapScreenReadInterval";
}
