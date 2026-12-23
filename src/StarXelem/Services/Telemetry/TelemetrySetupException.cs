namespace StarXelem.Services.Telemetry;

/// <summary>Connexion impossible faute de réglage. Le message, en français, est affiché tel quel au joueur.</summary>
public class TelemetrySetupException(string message) : Exception(message);
