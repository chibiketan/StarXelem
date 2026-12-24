using System.Runtime.InteropServices;
using StarXelem.Services.Win32;

namespace StarXelem.Services.Triggers;

/// <summary>
/// Écoute passive des appuis de touches quand une autre application est au premier plan (Raw Input, <c>RIDEV_INPUTSINK</c>).
/// </summary>
/// <remarks>
/// Star Citizen ouvre le clavier par DirectInput avec <c>DISCL_NOWINKEY</c>, ce qui désactive aussi les raccourcis <c>RegisterHotKey</c>
/// des autres applications (<c>RIDEV_NOHOTKEYS</c>) tant que le jeu est au premier plan. Dans les autres cas, Windows consomme le raccourci
/// et cette écoute ne le voit pas : les deux voies se complètent.
/// Windows n'accepte qu'une inscription au clavier par processus : l'écoute est donc partagée par tous les raccourcis. Les touches sont
/// comparées au raccourci puis oubliées, rien n'est enregistré, et la touche reste transmise au jeu.
/// </remarks>
internal static class RawKeyboardListener
{
    private static readonly Lock Gate = new();
    private static readonly List<Action<uint>> Handlers = [];
    private static MessageLoopThread? _loop;

    /// <summary>
    /// Appelle <paramref name="onKeyDown"/> avec le code virtuel de chaque touche qui s'enfonce (sans la répétition automatique), sur le
    /// thread de l'écoute. L'écoute s'arrête avec le dernier abonné.
    /// </summary>
    /// <returns>L'abonnement, ou <c>null</c> si l'écoute n'a pas pu démarrer.</returns>
    public static IDisposable? Subscribe(Action<uint> onKeyDown)
    {
        lock (Gate)
        {
            if (_loop is null && !Start())
            {
                return null;
            }
            Handlers.Add(onKeyDown);
            return new Subscription(onKeyDown);
        }
    }

    private static void Unsubscribe(Action<uint> onKeyDown)
    {
        lock (Gate)
        {
            if (Handlers.Remove(onKeyDown) && Handlers.Count == 0)
            {
                // sans attendre : la boucle prend aussi ce verrou pour lire la liste des abonnés
                _loop?.Stop(wait: false);
                _loop = null;
            }
        }
    }

    private static bool Start()
    {
        // propres à cette boucle : la précédente peut finir de s'arrêter pendant que celle-ci démarre
        var window = IntPtr.Zero;
        var down = new HashSet<uint>();
        return MessageLoopThread.TryStart("StarXelem.RawKeyboard", () => CreateListenerWindow(out window), msg => OnMessage(msg, down),
            () => NativeMethods.DestroyWindow(window), out _loop, out _);
    }

    /// <summary>Crée la fenêtre invisible, réservée aux messages, que <c>RIDEV_INPUTSINK</c> exige, et y inscrit le clavier.</summary>
    private static string? CreateListenerWindow(out IntPtr window)
    {
        window = NativeMethods.CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, NativeMethods.HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (window == IntPtr.Zero)
        {
            return "Fenêtre de messages refusée par Windows.";
        }
        var device = new RAWINPUTDEVICE
        {
            usUsagePage = NativeMethods.HID_USAGE_PAGE_GENERIC, usUsage = NativeMethods.HID_USAGE_KEYBOARD, dwFlags = NativeMethods.RIDEV_INPUTSINK, hwndTarget = window,
        };
        if (NativeMethods.RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            return null;
        }
        NativeMethods.DestroyWindow(window);
        return "Écoute du clavier refusée par Windows.";
    }

    private static void OnMessage(MSG msg, HashSet<uint> down)
    {
        if (msg.message != NativeMethods.WM_INPUT || ReadKey(msg.lParam) is not var (key, isDown))
        {
            return;
        }
        if (!isDown)
        {
            down.Remove(key);
        }
        else if (down.Add(key))
        {
            Notify(key);
        }
    }

    private static void Notify(uint key)
    {
        Action<uint>[] handlers;
        lock (Gate)
        {
            handlers = [.. Handlers];
        }
        foreach (var handler in handlers)
        {
            handler(key);
        }
    }

    private static (uint Key, bool IsDown)? ReadKey(IntPtr rawInput)
    {
        var size = (uint)Marshal.SizeOf<RAWINPUTKEYBOARD>();
        if (NativeMethods.GetRawInputData(rawInput, NativeMethods.RID_INPUT, out var data, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>()) == uint.MaxValue
            || data.header.dwType != NativeMethods.RIM_TYPEKEYBOARD)
        {
            return null;
        }
        return (data.VKey, (data.Flags & NativeMethods.RI_KEY_BREAK) == 0);
    }

    private sealed class Subscription(Action<uint> handler) : IDisposable
    {
        private Action<uint>? _handler = handler;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _handler, null) is { } h)
            {
                Unsubscribe(h);
            }
        }
    }
}
