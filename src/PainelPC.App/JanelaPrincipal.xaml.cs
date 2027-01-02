using System.Windows;
using PainelPC.App.Modelos;

namespace PainelPC.App;

public partial class JanelaPrincipal : Window
{
    public JanelaPrincipal()
    {
        InitializeComponent();
        Loaded += (_, _) => Menu.Focus();
        StateChanged += (_, _) =>
        {
            if (DataContext is JanelaPrincipalViewModel modelo)
            {
                modelo.Minimizado = WindowState == WindowState.Minimized;
            }
        };
    }
}
