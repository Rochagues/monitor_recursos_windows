using PainelPC.Core;
using PainelPC.Core.Navegacao;

namespace PainelPC.Testes;

public sealed class NavegacaoECaminhosTestes
{
    [Fact]
    public void Ha_uma_secao_para_cada_tela_do_plano()
    {
        string[] esperadas =
        [
            "Visão geral", "Processos", "Inicialização, serviços e tarefas", "Histórico", "Notas",
            "Otimizações", "Alterações", "Conhecimento e ignorados", "Configurações",
        ];

        Assert.Equal(esperadas, CatalogoDeSecoes.Todas.Select(s => s.Titulo));
        Assert.Equal(esperadas.Length, CatalogoDeSecoes.Todas.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void Banco_e_logs_ficam_dentro_da_pasta_de_dados()
    {
        var caminhos = new CaminhosDoApp("dados");

        Assert.Equal(Path.Combine("dados", "painelpc.db"), caminhos.ArquivoDoBanco);
        Assert.Equal(Path.Combine("dados", "logs"), caminhos.PastaDeLogs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Pasta_de_dados_vazia_e_recusada(string pasta) =>
        Assert.Throws<ArgumentException>(() => new CaminhosDoApp(pasta));
}
