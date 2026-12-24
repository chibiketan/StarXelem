using System.Text.Json;
using StarXelem.Models;

namespace StarXelem.Services;

public class StarCitizenClientWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;

    public event EventHandler<LoginData>? LoginDataChanged;

    public StarCitizenClientWatcher(string starCitizenBaseFolder)
    {
        _watcher = new FileSystemWatcher
        {
            Path = starCitizenBaseFolder,
            IncludeSubdirectories = true,
            Filter = "loginData.json",
            NotifyFilter = NotifyFilters.LastWrite
        };
        _watcher.Changed += OnChanged;
    }

    public void Start()
    {
        _watcher.EnableRaisingEvents = true;
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        // Appelé hors de toute tâche : une exception non interceptée ici arrêterait l'application.
        var loginData = TryRead(e.FullPath);

        if (loginData == null)
            return;

        LoginDataChanged?.Invoke(this, loginData);
    }

    /// <summary>
    /// Lit le fichier sans gêner le jeu. Renvoie <c>null</c> s'il est absent, vide ou en cours d'écriture :
    /// une nouvelle notification suit quand le jeu finit de l'écrire.
    /// </summary>
    private static LoginData? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<LoginData>(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public async Task<LoginData> WaitForLoginData()
    {
        var tcs = new TaskCompletionSource<LoginData>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Le jeu réécrit le fichier à chaque lancement : seule la première notification termine l'attente.
        void OnLoginData(object? sender, LoginData data) => tcs.TrySetResult(data);

        // Abonnement avant la lecture, pour ne pas manquer une écriture faite entre les deux.
        LoginDataChanged += OnLoginData;
        try
        {
            var targetFile = Directory.GetFiles(_watcher.Path, "loginData.json", SearchOption.AllDirectories).FirstOrDefault();
            if (targetFile != null && TryRead(targetFile) is { } loginData)
                return loginData;

            return await tcs.Task;
        }
        finally
        {
            LoginDataChanged -= OnLoginData;
        }
    }

    public void Dispose()
    {
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnChanged;
        _watcher.Dispose();
    }
}