using Microsoft.Extensions.Logging;
using PainelPC.Core.Logs;

namespace PainelPC.Testes;

public sealed class ProvedorDeLogEmArquivoTestes : IDisposable
{
    private readonly PastaTemporaria _pasta = new();
    private readonly RelogioFixo _relogio = new(new DateTimeOffset(2030, 3, 20, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _pasta.Dispose();

    [Fact]
    public void Grava_nivel_categoria_mensagem_e_excecao()
    {
        var log = Criar();

        log.LogError(new InvalidOperationException("quebrou"), "Falha em {Item}", "coleta");

        var texto = File.ReadAllText(Arquivo("painelpc-20300320.log"));
        Assert.Contains("[ERR] Teste: Falha em coleta", texto);
        Assert.Contains("InvalidOperationException: quebrou", texto);
    }

    [Fact]
    public void Ignora_niveis_abaixo_do_minimo()
    {
        Criar().LogDebug("detalhe");

        Assert.Empty(Directory.GetFiles(_pasta.Caminho));
    }

    [Fact]
    public void Quebra_de_linha_na_mensagem_nao_cria_outra_entrada()
    {
        Criar().LogInformation("Nome: {Nome}", "x\r\n2030-01-01 [ERR] falso");

        Assert.Single(File.ReadAllLines(Arquivo("painelpc-20300320.log")));
    }

    [Fact]
    public void Divide_o_arquivo_quando_passa_do_tamanho()
    {
        var log = Criar(tamanhoMaximo: 10);

        log.LogInformation("primeira");
        log.LogInformation("segunda");

        Assert.Contains("primeira", File.ReadAllText(Arquivo("painelpc-20300320.log")));
        Assert.Contains("segunda", File.ReadAllText(Arquivo("painelpc-20300320.1.log")));
    }

    [Fact]
    public void Apaga_somente_os_logs_antigos()
    {
        File.WriteAllText(Arquivo("painelpc-20300306.log"), "antigo");
        File.WriteAllText(Arquivo("painelpc-20300307.log"), "recente");
        File.WriteAllText(Arquivo("outro.log"), "de outra origem");

        Criar(diasMantidos: 14).LogInformation("hoje");

        Assert.False(File.Exists(Arquivo("painelpc-20300306.log")));
        Assert.True(File.Exists(Arquivo("painelpc-20300307.log")));
        Assert.True(File.Exists(Arquivo("outro.log")));
    }

    [Fact]
    public void Falha_de_gravacao_nao_lanca_excecao()
    {
        var arquivoNoLugarDaPasta = Arquivo("ocupado");
        File.WriteAllText(arquivoNoLugarDaPasta, string.Empty);
        using var provedor = new ProvedorDeLogEmArquivo(arquivoNoLugarDaPasta, relogio: _relogio);

        var erro = Record.Exception(() => provedor.CreateLogger("Teste").LogInformation("x"));

        Assert.Null(erro);
    }

    private ILogger Criar(long tamanhoMaximo = 1024 * 1024, int diasMantidos = 14) =>
        new ProvedorDeLogEmArquivo(
                _pasta.Caminho, LogLevel.Information, _relogio, tamanhoMaximo, diasMantidos)
            .CreateLogger("Teste");

    private string Arquivo(string nome) => Path.Combine(_pasta.Caminho, nome);

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
