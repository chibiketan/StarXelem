using System.Diagnostics.CodeAnalysis;

namespace StarXelem.Services.Win32;

/// <summary>Fil dédié avec sa boucle de messages Windows, pour les fonctions qui livrent leurs notifications par message.</summary>
internal sealed class MessageLoopThread
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<string?> _setup;
    private readonly Action<MSG>? _onMessage;
    private readonly Action _cleanup;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly Thread _thread;
    private volatile bool _isAbandoned;
    private uint _threadId;
    private string? _setupError;

    private MessageLoopThread(string name, Func<string?> setup, Action<MSG>? onMessage, Action cleanup, bool isSta)
    {
        _setup = setup;
        _onMessage = onMessage;
        _cleanup = cleanup;
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        if (isSta)
        {
            _thread.SetApartmentState(ApartmentState.STA);
        }
    }

    /// <summary>Lance le fil et attend la fin de sa préparation.</summary>
    /// <param name="setup">Préparation, sur le fil de la boucle ; rend l'erreur, ou <c>null</c>. En cas d'erreur, elle libère elle-même ce qu'elle a pris.</param>
    /// <param name="onMessage">Reçoit chaque message avant sa fenêtre.</param>
    /// <param name="cleanup">Libération, sur le fil de la boucle, quand celle-ci s'arrête.</param>
    /// <returns>Faux si la préparation a échoué ou n'a pas répondu à temps (<paramref name="error"/> est alors <c>null</c>).</returns>
    public static bool TryStart(string name, Func<string?> setup, Action<MSG>? onMessage, Action cleanup, [NotNullWhen(true)] out MessageLoopThread? loop,
        out string? error, bool isSta = false)
    {
        loop = new MessageLoopThread(name, setup, onMessage, cleanup, isSta);
        loop._thread.Start();
        if (!loop._ready.Wait(StartTimeout))
        {
            loop._isAbandoned = true;
            loop = null;
            error = null;
            return false;
        }
        error = loop._setupError;
        if (error is not null)
        {
            loop = null;
        }
        return loop is not null;
    }

    /// <summary>Arrête la boucle.</summary>
    /// <param name="wait">Attend la fin du fil ; à éviter si l'appelant tient un verrou que <c>onMessage</c> prend aussi.</param>
    public void Stop(bool wait = true)
    {
        NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
        if (wait)
        {
            _thread.Join(StopTimeout);
        }
    }

    private void Run()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _setupError = _setup();
        _ready.Set();
        if (_setupError is not null)
        {
            return;
        }
        try
        {
            while (!_isAbandoned && NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                _onMessage?.Invoke(msg);
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        finally
        {
            _cleanup();
        }
    }
}
