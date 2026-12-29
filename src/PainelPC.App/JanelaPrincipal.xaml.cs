using System.Windows;

namespace PainelPC.App;

public partial class JanelaPrincipal : Window
{
    public JanelaPrincipal()
    {
        InitializeComponent();
        Loaded += (_, _) => Menu.Focus();
    }
}
