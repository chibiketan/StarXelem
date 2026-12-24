using StarXelem.Models;
using StarXelem.Services;

namespace StarXelem.Tests.Connection;

/// <summary>Surveillance de loginData.json : le jeu réécrit ce fichier à chaque lancement.</summary>
public sealed class StarCitizenClientWatcherTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _folder = Directory.CreateTempSubdirectory("starxelem-watcher-").FullName;

    private string LoginFile => Path.Combine(_folder, "loginData.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Relancer_le_jeu_ne_fait_pas_planter_l_application()
    {
        using var watcher = new StarCitizenClientWatcher(_folder);
        watcher.Start();
        var login = watcher.WaitForLoginData();

        // Premier lancement : l'attente se termine.
        Write("premier");
        Assert.Equal("premier", (await login.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Username);

        // Fermeture puis second lancement : une exception ici, levée hors de toute tâche, arrêterait le processus.
        var second = NextLogin(watcher, "second");
        File.Delete(LoginFile);
        Write("second");
        await second.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Un_fichier_vide_ou_incomplet_est_ignore()
    {
        using var watcher = new StarCitizenClientWatcher(_folder);
        watcher.Start();
        var login = watcher.WaitForLoginData();

        await File.WriteAllTextAsync(LoginFile, "{ \"username\": ", TestContext.Current.CancellationToken);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.False(login.IsCompleted);

        Write("complet");
        Assert.Equal("complet", (await login.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Username);
    }

    private void Write(string username) => File.WriteAllText(LoginFile, $$"""{ "username": "{{username}}" }""");

    private static Task NextLogin(StarCitizenClientWatcher watcher, string username)
    {
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.LoginDataChanged += (_, data) =>
        {
            if (data.Username == username)
                seen.TrySetResult();
        };
        return seen.Task;
    }
}
