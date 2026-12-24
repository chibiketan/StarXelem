using Avalonia;

namespace StarXelem.Services.Telemetry;

/// <summary>Lecture des réglages de télémétrie dans le profil du jeu, pour le canal sélectionné dans StarXelem.</summary>
public interface IGameTelemetryProfileService
{
    /// <summary>Relit le profil à chaque appel : le joueur peut régénérer sa phrase secrète à tout moment.</summary>
    GameTelemetryProfile Read();

    /// <summary>Résolution réglée dans le jeu, ou <c>null</c> si le profil ne la donne pas.</summary>
    PixelSize? ReadRenderSize();
}
