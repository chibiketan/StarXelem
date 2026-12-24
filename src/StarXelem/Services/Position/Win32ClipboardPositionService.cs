using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Position;

/// <summary>
/// Écoute du presse-papiers par <c>AddClipboardFormatListener</c> : une fenêtre de messages (<c>HWND_MESSAGE</c>) sur un fil dédié reçoit
/// <c>WM_CLIPBOARDUPDATE</c>. L'heure est prise dès la notification (moins de 10 ms après la copie), avant la lecture du texte.
/// </summary>
public sealed class Win32ClipboardPositionService : PlayerPositionServiceBase
{
    private const uint WM_CLIPBOARDUPDATE = 0x031D;
    private const uint WM_CLOSE = 0x0010;
    private const uint CF_UNICODETEXT = 13;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly ILogger<Win32ClipboardPositionService> _logger;
    private readonly WndProc _wndProc;
    private Thread? _thread;
    private IntPtr _hwnd;

    public Win32ClipboardPositionService(INetworkTimeService time, ILogger<Win32ClipboardPositionService> logger) : base(time)
    {
        _logger = logger;
        _wndProc = WindowProc; // gardé en champ : le délégué ne doit pas être collecté tant que la fenêtre existe
    }

    public override bool IsListening => _thread is not null;

    public override bool StartListening(out string? error)
    {
        error = null;
        if (_thread is not null)
        {
            return true;
        }
        string? threadError = null;
        using var ready = new ManualResetEventSlim(false);
        var thread = new Thread(() => Run(ready, e => threadError = e)) { IsBackground = true, Name = "StarXelem.Clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(5)))
        {
            error = "L'écoute du presse-papiers n'a pas répondu à temps.";
            return false;
        }
        if (threadError is not null)
        {
            error = threadError;
            thread.Join(TimeSpan.FromSeconds(2));
            return false;
        }
        _thread = thread;
        OnListeningChanged();
        return true;
    }

    public override void StopListening()
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }
        PostMessage(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        OnListeningChanged();
    }

    private void Run(ManualResetEventSlim ready, Action<string> fail)
    {
        var className = "StarXelem.Clipboard." + Environment.CurrentManagedThreadId;
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = className,
        };
        if (RegisterClassEx(ref wc) == 0)
        {
            fail($"Classe de fenêtre refusée par Windows (code {Marshal.GetLastPInvokeError()}).");
            ready.Set();
            return;
        }
        _hwnd = CreateWindowEx(0, className, "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero || !AddClipboardFormatListener(_hwnd))
        {
            fail($"Écoute du presse-papiers refusée par Windows (code {Marshal.GetLastPInvokeError()}).");
            if (_hwnd != IntPtr.Zero)
            {
                DestroyWindow(_hwnd);
            }
            UnregisterClass(className, wc.hInstance);
            ready.Set();
            return;
        }
        ready.Set();
        try
        {
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        finally
        {
            UnregisterClass(className, wc.hInstance);
            _hwnd = IntPtr.Zero;
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_CLIPBOARDUPDATE:
                var pcUtc = DateTime.UtcNow;
                try
                {
                    if (TryReadClipboardText(hwnd, out var text))
                    {
                        Process(text, pcUtc);
                    }
                    else
                    {
                        _logger.LogWarning("Presse-papiers occupé par une autre application : copie non lue.");
                        RejectCopy("une autre application occupait le presse-papiers. Si c'était /showlocation, recopiez la réponse.");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lecture du presse-papiers impossible.");
                }
                return IntPtr.Zero;
            case WM_CLOSE:
                RemoveClipboardFormatListener(hwnd);
                DestroyWindow(hwnd);
                PostQuitMessage(0);
                return IntPtr.Zero;
            default:
                return DefWindowProc(hwnd, msg, wParam, lParam);
        }
    }

    /// <summary>Texte Unicode du presse-papiers ; une autre application peut le tenir ouvert un instant : on réessaie pendant 250 ms.</summary>
    /// <param name="text">Texte lu, ou null si le presse-papiers contient autre chose.</param>
    /// <returns>Faux si le presse-papiers est resté occupé.</returns>
    private static bool TryReadClipboardText(IntPtr owner, out string? text)
    {
        text = null;
        for (var i = 0; !OpenClipboard(owner); i++)
        {
            if (i == 50)
            {
                return false;
            }
            Thread.Sleep(5);
        }
        try
        {
            var handle = GetClipboardData(CF_UNICODETEXT);
            if (handle == IntPtr.Zero)
            {
                return true;
            }
            var p = GlobalLock(handle);
            try
            {
                text = p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p);
                return true;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    public override void Dispose()
    {
        StopListening();
        base.Dispose();
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClass(string className, IntPtr hInstance);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG msg);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessage(ref MSG msg);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int code);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);
}
