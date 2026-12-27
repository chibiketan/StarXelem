using System.Runtime.InteropServices;
using Avalonia.Input;
using Microsoft.Extensions.Logging;
using StarXelem.Services.Win32;

namespace StarXelem.Services.Triggers;

/// <summary>
/// Enregistre un raccourci clavier global via <c>RegisterHotKey</c> Win32, sur un thread dédié muni de sa
/// propre boucle de messages (<c>GetMessage</c>) : ne nécessite aucune fenêtre et fonctionne même quand
/// une autre application a le focus.
/// </summary>
/// <remarks>
/// Star Citizen empêche Windows de livrer ce raccourci tant qu'il est au premier plan : <see cref="RawKeyboardListener"/> prend alors le
/// relais. Le raccourci est consommé quand Windows le livre ; en jeu, il est aussi transmis au jeu.
/// </remarks>
public class Win32GlobalHotkeyService : IGlobalHotkeyService
{
    private const int HotkeyId = 0xB00C; // arbitraire, unique au sein du process

    private readonly ILogger<Win32GlobalHotkeyService> _logger;
    private MessageLoopThread? _loop;
    private IDisposable? _rawKeyboard;

    public event EventHandler? Triggered;
    public event EventHandler? StatusChanged;

    private TriggerStatus _status = TriggerStatus.Disabled;
    public TriggerStatus Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Win32GlobalHotkeyService(ILogger<Win32GlobalHotkeyService> logger)
    {
        _logger = logger;
    }

    public bool TryApply(TriggerSettings settings, out string? error)
    {
        Stop();
        error = null;

        if (!settings.Enabled || settings.Kind != TriggerKind.Keyboard)
        {
            Status = TriggerStatus.Disabled;
            return true;
        }

        if (!HotkeyKeyMapping.TryGetVirtualKey(settings.Key, out var vk))
        {
            error = $"La touche '{settings.Key}' n'est pas prise en charge pour le raccourci de scan.";
            return false;
        }

        var mods = ToModifierFlags(settings.Modifiers);
        if (mods == 0)
        {
            error = "Choisissez au moins un modificateur (Ctrl, Alt ou Shift).";
            return false;
        }

        if (!MessageLoopThread.TryStart("StarXelem.Hotkey", () => Register(mods, vk), OnMessage, () => NativeMethods.UnregisterHotKey(IntPtr.Zero, HotkeyId), out _loop, out error))
        {
            error ??= "Le service de raccourci n'a pas répondu à temps.";
            Status = TriggerStatus.Error;
            return false;
        }

        _rawKeyboard = RawKeyboardListener.Subscribe(key =>
        {
            if (key == vk && PressedModifiers() == mods)
            {
                RaiseTriggered();
            }
        });
        if (_rawKeyboard is null)
        {
            _logger.LogWarning("Écoute du clavier indisponible : le raccourci peut rester sans effet quand le jeu est au premier plan");
        }
        Status = TriggerStatus.Active;
        return true;
    }

    public void Stop()
    {
        _rawKeyboard?.Dispose();
        _rawKeyboard = null;
        _loop?.Stop();
        _loop = null;
        Status = TriggerStatus.Disabled;
    }

    /// <summary>Inscrit le raccourci sur le fil de la boucle, qui en recevra les messages.</summary>
    private string? Register(uint mods, uint vk)
    {
        if (NativeMethods.RegisterHotKey(IntPtr.Zero, HotkeyId, mods | NativeMethods.MOD_NOREPEAT, vk))
        {
            return null;
        }
        var error = $"Ce raccourci est déjà utilisé par une autre application (code Windows {Marshal.GetLastPInvokeError()}).";
        _logger.LogWarning("RegisterHotKey a échoué : {Error}", error);
        return error;
    }

    private void OnMessage(MSG msg)
    {
        if (msg.message == NativeMethods.WM_HOTKEY)
        {
            RaiseTriggered();
        }
    }

    private void RaiseTriggered()
    {
        try
        {
            Triggered?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur dans le gestionnaire Triggered.");
        }
    }

    /// <summary>Modificateurs enfoncés à cet instant : comme <c>RegisterHotKey</c>, il faut exactement ceux du raccourci.</summary>
    private static uint PressedModifiers()
    {
        static bool IsDown(int key) => NativeMethods.GetAsyncKeyState(key) < 0;

        uint flags = 0;
        if (IsDown(NativeMethods.VK_CONTROL)) flags |= NativeMethods.MOD_CONTROL;
        if (IsDown(NativeMethods.VK_MENU)) flags |= NativeMethods.MOD_ALT;
        if (IsDown(NativeMethods.VK_SHIFT)) flags |= NativeMethods.MOD_SHIFT;
        return flags;
    }

    private static uint ToModifierFlags(KeyModifiers modifiers)
    {
        uint flags = 0;
        if (modifiers.HasFlag(KeyModifiers.Control)) flags |= NativeMethods.MOD_CONTROL;
        if (modifiers.HasFlag(KeyModifiers.Alt)) flags |= NativeMethods.MOD_ALT;
        if (modifiers.HasFlag(KeyModifiers.Shift)) flags |= NativeMethods.MOD_SHIFT;
        return flags;
    }

    public void Dispose() => Stop();
}
