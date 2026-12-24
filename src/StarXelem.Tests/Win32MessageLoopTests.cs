using Avalonia.Input;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Position;
using StarXelem.Services.Triggers;

namespace StarXelem.Tests;

/// <summary>Services qui reçoivent des messages de Windows : démarrage, arrêt et refus.</summary>
public class Win32MessageLoopTests
{
    private static readonly TriggerSettings Unusual = new(true, TriggerKind.Keyboard, Key.F11, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, null);

    [Fact]
    public void Ecoute_du_presse_papiers_relancable()
    {
        using var service = new Win32ClipboardPositionService(new DesignNetworkTimeService(), NullLogger<Win32ClipboardPositionService>.Instance);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(service.StartListening(out var error), error);
            Assert.True(service.IsListening);
            service.StopListening();
            Assert.False(service.IsListening);
        }
    }

    [Fact]
    public void Raccourci_libere_a_l_arret_et_refuse_s_il_est_pris()
    {
        using var first = new Win32GlobalHotkeyService(NullLogger<Win32GlobalHotkeyService>.Instance);
        using var second = new Win32GlobalHotkeyService(NullLogger<Win32GlobalHotkeyService>.Instance);

        Assert.True(first.TryApply(Unusual, out var error), error);
        Assert.Equal(TriggerStatus.Active, first.Status);
        Assert.False(second.TryApply(Unusual, out error));
        Assert.Contains("déjà utilisé", error);
        Assert.Equal(TriggerStatus.Error, second.Status);

        first.Stop();
        Assert.Equal(TriggerStatus.Disabled, first.Status);
        Assert.True(second.TryApply(Unusual, out error), error);
        Assert.Equal(TriggerStatus.Active, second.Status);
    }
}
