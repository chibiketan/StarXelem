using Avalonia;

namespace StarXelem.Services.Position.Screen;

public enum ScreenReadStatus
{
    Off,

    /// <summary>Le jeu n'est pas lancé, ou sa fenêtre est réduite : rien n'est capturé.</summary>
    GameNotFound,

    Reading,

    /// <summary>Rien n'a été lu depuis plus de <see cref="IScreenPositionService.UnreadableAfter"/>.</summary>
    Unreadable,
}

/// <summary>
/// Lit à intervalle régulier la position affichée par le jeu (<c>r_DisplayInfo 1</c>) et la publie dans <see cref="IPlayerPositionService"/>.
/// Seul le coin en haut à droite de la fenêtre du jeu est capturé.
/// </summary>
public interface IScreenPositionService : IDisposable
{
    /// <summary>Commande à taper dans la console du jeu pour afficher la position.</summary>
    const string GameCommand = "r_DisplayInfo 1";

    static readonly IReadOnlyList<int> IntervalChoices = [1, 2, 5, 10];

    static readonly TimeSpan UnreadableAfter = TimeSpan.FromSeconds(10);

    bool IsEnabled { get; }

    TimeSpan Interval { get; }

    ScreenReadStatus Status { get; }

    /// <summary>Zone de l'écran lue en dernier, en pixels ; rien ne doit la cacher.</summary>
    PixelRect? ReadArea { get; }

    /// <summary>Activation, rythme ou état changés (fil quelconque).</summary>
    event EventHandler? StateChanged;

    /// <summary>Relit les réglages et reprend la lecture si elle était active.</summary>
    Task StartAsync();

    Task SetEnabledAsync(bool isEnabled);

    Task SetIntervalAsync(int seconds);
}

/// <summary>Implémentation inerte utilisée en mode design.</summary>
public sealed class DesignScreenPositionService : IScreenPositionService
{
    public bool IsEnabled => false;

    public TimeSpan Interval => TimeSpan.FromSeconds(1);

    public ScreenReadStatus Status => ScreenReadStatus.Off;

    public PixelRect? ReadArea => null;

    public event EventHandler? StateChanged { add { } remove { } }

    public Task StartAsync() => Task.CompletedTask;

    public Task SetEnabledAsync(bool isEnabled) => Task.CompletedTask;

    public Task SetIntervalAsync(int seconds) => Task.CompletedTask;

    public void Dispose()
    {
    }
}
