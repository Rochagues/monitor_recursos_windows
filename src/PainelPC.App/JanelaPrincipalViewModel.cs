using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PainelPC.Core;
using PainelPC.Core.Navegacao;

namespace PainelPC.App;

public sealed record Detalhe(string Rotulo, string Valor);

public sealed record PaginaViewModel(
    string Titulo, string Descricao, string Situacao, IReadOnlyList<Detalhe> Detalhes);

public sealed class JanelaPrincipalViewModel : ObservableObject
{
    private PaginaViewModel _selecionada;

    public JanelaPrincipalViewModel(CaminhosDoApp caminhos, int versaoDoBanco)
    {
        Paginas = CatalogoDeSecoes.Todas
            .Select(secao => new PaginaViewModel(
                secao.Titulo,
                secao.Descricao,
                $"Ainda não implementado. Previsto para a fase {secao.FasePrevista}.",
                secao.Id == CatalogoDeSecoes.Configuracoes
                    ?
                    [
                        new Detalhe("Pasta de dados", caminhos.PastaDeDados),
                        new Detalhe("Banco de dados", caminhos.ArquivoDoBanco),
                        new Detalhe("Versão do banco", versaoDoBanco.ToString(CultureInfo.CurrentCulture)),
                        new Detalhe("Pasta de logs", caminhos.PastaDeLogs),
                    ]
                    : []))
            .ToList();
        _selecionada = Paginas[0];
    }

    public IReadOnlyList<PaginaViewModel> Paginas { get; }

    public PaginaViewModel Selecionada
    {
        get => _selecionada;
        set
        {
            // A lista pode informar "nada selecionado"; a tela atual é mantida.
            if (value is not null)
            {
                SetProperty(ref _selecionada, value);
            }
        }
    }
}
