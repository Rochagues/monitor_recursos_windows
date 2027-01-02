using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PainelPC.App.Modelos;
using PainelPC.Core.Monitoramento;

namespace PainelPC.App.Telas;

public partial class ProcessosView : UserControl
{
    public ProcessosView()
    {
        InitializeComponent();
        Loaded += (_, _) => MarcarColuna();
    }

    private ProcessosViewModel? Modelo => DataContext as ProcessosViewModel;

    /// <summary>A ordenação é feita pelo modelo, para manter os processos dentro dos grupos.</summary>
    private void AoOrdenar(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (Modelo is { } modelo && Enum.TryParse<Coluna>(e.Column.SortMemberPath, out var coluna))
        {
            modelo.Ordenar(coluna);
            MarcarColuna();
        }
    }

    private void MarcarColuna()
    {
        if (Modelo is not { } modelo)
        {
            return;
        }

        foreach (var coluna in Grade.Columns)
        {
            coluna.SortDirection = coluna.SortMemberPath == modelo.Opcoes.Ordem.ToString()
                ? modelo.Opcoes.Descendente ? ListSortDirection.Descending : ListSortDirection.Ascending
                : null;
        }
    }

    private void AoExpandir(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LinhaViewModel linha })
        {
            Modelo?.Expandir(linha);
        }
    }

    /// <summary>Setas direita e esquerda abrem e fecham o grupo selecionado.</summary>
    private void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right && Modelo is { Selecionada: { EhGrupo: true } linha } modelo)
        {
            modelo.Expandir(linha, e.Key == Key.Right);
            e.Handled = true;
        }
    }
}
