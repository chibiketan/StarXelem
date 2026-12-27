using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Win32;

namespace StarXelem.Services.Position;

/// <summary>
/// Écoute du presse-papiers par <c>AddClipboardFormatListener</c> : une fenêtre de messages (<c>HWND_MESSAGE</c>) sur un fil dédié reçoit
/// <c>WM_CLIPBOARDUPDATE</c>. L'heure est prise dès la notification (moins de 10 ms après la copie), avant la lecture du texte.
/// </summary>
public sealed class Win32ClipboardPositionService : PlayerPositionServiceBase
{
    private readonly ILogger<Win32ClipboardPositionService> _logger;
    private readonly WndProc _wndProc;
    private MessageLoopThread? _loop;
    private IntPtr _hwnd;
    private string _className = "";
    private IntPtr _instance;

    public Win32ClipboardPositionService(INetworkTimeService time, ILogger<Win32ClipboardPositionService> logger) : base(time)
    {
        _logger = logger;
        _wndProc = WindowProc; // gardé en champ : le délégué ne doit pas être collecté tant que la fenêtre existe
    }

    public override bool IsListening => _loop is not null;

    public override bool StartListening(out string? error)
    {
        error = null;
        if (_loop is not null)
        {
            return true;
        }
        if (!MessageLoopThread.TryStart("StarXelem.Clipboard", CreateListenerWindow, onMessage: null, DestroyListenerWindow, out _loop, out error, isSta: true))
        {
            error ??= "L'écoute du presse-papiers n'a pas répondu à temps.";
            return false;
        }
        OnListeningChanged();
        return true;
    }

    public override void StopListening()
    {
        if (_loop is null)
        {
            return;
        }
        _loop.Stop();
        _loop = null;
        OnListeningChanged();
    }

    /// <summary>Crée la fenêtre de messages et l'inscrit au presse-papiers, sur le fil de la boucle.</summary>
    /// <returns>Raison du refus de Windows, ou <c>null</c>.</returns>
    private string? CreateListenerWindow()
    {
        _className = "StarXelem.Clipboard." + Environment.CurrentManagedThreadId;
        _instance = NativeMethods.GetModuleHandle(null);
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = _instance,
            lpszClassName = _className,
        };
        if (NativeMethods.RegisterClassEx(ref wc) == 0)
        {
            return $"Classe de fenêtre refusée par Windows (code {Marshal.GetLastPInvokeError()}).";
        }
        _hwnd = NativeMethods.CreateWindowEx(0, _className, "", 0, 0, 0, 0, 0, NativeMethods.HWND_MESSAGE, IntPtr.Zero, _instance, IntPtr.Zero);
        if (_hwnd != IntPtr.Zero && NativeMethods.AddClipboardFormatListener(_hwnd))
        {
            return null;
        }
        var error = $"Écoute du presse-papiers refusée par Windows (code {Marshal.GetLastPInvokeError()}).";
        DestroyListenerWindow();
        return error;
    }

    private void DestroyListenerWindow()
    {
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(_hwnd);
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        NativeMethods.UnregisterClass(_className, _instance);
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != NativeMethods.WM_CLIPBOARDUPDATE)
        {
            return NativeMethods.DefWindowProc(hwnd, msg, wParam, lParam);
        }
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
    }

    /// <summary>Texte Unicode du presse-papiers ; une autre application peut le tenir ouvert un instant : on réessaie pendant 250 ms.</summary>
    /// <param name="text">Texte lu, ou null si le presse-papiers contient autre chose.</param>
    /// <returns>Faux si le presse-papiers est resté occupé.</returns>
    private static bool TryReadClipboardText(IntPtr owner, out string? text)
    {
        text = null;
        for (var i = 0; !NativeMethods.OpenClipboard(owner); i++)
        {
            if (i == 50)
            {
                return false;
            }
            Thread.Sleep(5);
        }
        try
        {
            var handle = NativeMethods.GetClipboardData(NativeMethods.CF_UNICODETEXT);
            if (handle == IntPtr.Zero)
            {
                return true;
            }
            var p = NativeMethods.GlobalLock(handle);
            try
            {
                text = p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p);
                return true;
            }
            finally
            {
                NativeMethods.GlobalUnlock(handle);
            }
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    public override void Dispose()
    {
        StopListening();
        base.Dispose();
    }
}
