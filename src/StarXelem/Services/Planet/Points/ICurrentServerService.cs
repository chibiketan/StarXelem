using StarXelem.Models;

namespace StarXelem.Services.Planet.Points;

/// <summary>Serveur sur lequel le joueur se trouve.</summary>
public interface ICurrentServerService
{
    /// <summary>Identifiant du serveur, ou null hors du jeu.</summary>
    string? Current { get; }

    /// <summary>Le serveur a pu changer (levé sur un fil quelconque).</summary>
    event EventHandler? Changed;
}

/// <summary>Serveur lu par la connexion au jeu dans son journal.</summary>
public sealed class CurrentServerService : ICurrentServerService
{
    private readonly IGrpcClientService _grpc;

    public CurrentServerService(IGrpcClientService grpc)
    {
        _grpc = grpc;
        _grpc.OnStatusChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public string? Current => AppConfig.MapServer ?? (_grpc.Status == GrpcConnectionStatus.InGame ? _grpc.CurrentShard : null);

    public event EventHandler? Changed;
}
