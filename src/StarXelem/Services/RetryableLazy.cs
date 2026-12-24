namespace StarXelem.Services;

/// <summary>
/// Lecture asynchrone faite au premier appel puis gardée. Un échec n'est pas gardé : l'appel suivant recommence, au lieu de renvoyer la même erreur
/// jusqu'au redémarrage de l'application (ce que ferait un <c>Lazy&lt;Task&gt;</c>).
/// </summary>
public sealed class RetryableLazy<T>(Func<Task<T>> read)
{
    private readonly Lock _lock = new();
    private Task<T>? _task;

    public Task<T> GetAsync()
    {
        lock (_lock)
        {
            if (_task is null or { IsFaulted: true } or { IsCanceled: true })
            {
                _task = read();
            }
            return _task;
        }
    }
}
