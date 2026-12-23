using System.Runtime.InteropServices;
using StarXelem.Services.Scan.Win32;

namespace StarXelem.Services.Scan;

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
    private static Thread? _thread;
    private static uint _threadId;

    /// <summary>
    /// Appelle <paramref name="onKeyDown"/> avec le code virtuel de chaque touche qui s'enfonce (sans la répétition automatique), sur le
    /// thread de l'écoute. L'écoute s'arrête avec le dernier abonné.
    /// </summary>
    /// <returns>L'abonnement, ou <c>null</c> si l'écoute n'a pas pu démarrer.</returns>
    public static IDisposable? Subscribe(Action<uint> onKeyDown)
    {
        lock (Gate)
        {
            if (_thread is null && !Start())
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
                NativeMethods.PostThreadMessage(_threadId, NativeMethods.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
                _thread = null;
            }
        }
    }

    private static bool Start()
    {
        using var ready = new ManualResetEventSlim(false);
        var started = false;
        var thread = new Thread(() => Run(ok =>
        {
            started = ok;
            ready.Set();
        })) { IsBackground = true, Name = "StarXelem.RawKeyboard" };
        thread.Start();
        ready.Wait();
        if (started)
        {
            _thread = thread;
        }
        return started;
    }

    private static void Run(Action<bool> ready)
    {
        // fenêtre invisible, réservée aux messages : RIDEV_INPUTSINK en exige une
        var window = NativeMethods.CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, NativeMethods.HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (window == IntPtr.Zero)
        {
            ready(false);
            return;
        }
        try
        {
            var device = new RAWINPUTDEVICE
            {
                usUsagePage = NativeMethods.HID_USAGE_PAGE_GENERIC, usUsage = NativeMethods.HID_USAGE_KEYBOARD, dwFlags = NativeMethods.RIDEV_INPUTSINK, hwndTarget = window,
            };
            if (!NativeMethods.RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
            {
                ready(false);
                return;
            }
            _threadId = NativeMethods.GetCurrentThreadId();
            ready(true);

            var down = new HashSet<uint>();
            while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == NativeMethods.WM_INPUT && ReadKey(msg.lParam) is var (key, isDown))
                {
                    if (!isDown)
                    {
                        down.Remove(key);
                    }
                    else if (down.Add(key))
                    {
                        Notify(key);
                    }
                }
                NativeMethods.DispatchMessage(ref msg); // libère les données de WM_INPUT
            }
        }
        finally
        {
            NativeMethods.DestroyWindow(window);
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
