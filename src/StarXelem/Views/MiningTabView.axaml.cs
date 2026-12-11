using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace StarXelem.Views;

public partial class MiningTabView : UserControl
{
    public MiningTabView()
    {
        InitializeComponent();
        // Les champs (masse, parts de la composition) sont validés à la perte du focus : Entrée la provoque, en donnant le focus à l'écran.
        Focusable = true;
        AddHandler(KeyDownEvent, OnFieldKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Source is not TextBox)
        {
            return;
        }
        Focus();
        e.Handled = true;
    }
}
