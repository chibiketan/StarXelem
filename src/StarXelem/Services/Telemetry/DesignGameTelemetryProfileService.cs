using Avalonia;

namespace StarXelem.Services.Telemetry;

/// <summary>Profil fictif pour le mode design : télémétrie activée, phrase présente.</summary>
public class DesignGameTelemetryProfileService : IGameTelemetryProfileService
{
    public GameTelemetryProfile Read() => new() { ChannelName = "LIVE", IsEnabled = true, Passphrase = "phrase-de-demonstration" };

    public PixelSize? ReadRenderSize() => null;
}
