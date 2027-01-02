using PainelPC.Core.Historico;
using PainelPC.Core.Monitoramento;
using PainelPC.Data;

namespace PainelPC.Testes;

// Os processos abaixo são dados de teste; a interface só mostra dados reais.
public sealed class MonitoramentoTestes
{
    private static Processo P(
        int pid, string nome, string grupo, double? cpu = 0, long? memoria = 0, string? fabricante = null) => new()
    {
        Pid = pid,
        Nome = nome,
        ChaveDoGrupo = grupo,
        NomeDoGrupo = grupo,
        Cpu = cpu,
        ConjuntoPrivado = memoria,
        Fabricante = fabricante,
    };

    private static IReadOnlyList<Linha> Montar(Opcoes opcoes, params Processo[] processos) =>
        MontadorDeLinhas.Montar(processos, opcoes, new HashSet<string>());

    [Fact]
    public void Agrupa_somando_e_abre_os_filhos()
    {
        Processo[] processos = [P(1, "a", "App", 2, 10), P(2, "a", "App", 3, 20), P(3, "b", "B", 4, 5)];

        var fechado = MontadorDeLinhas.Montar(processos, new Opcoes(), new HashSet<string>());
        var aberto = MontadorDeLinhas.Montar(processos, new Opcoes(), new HashSet<string> { "App" });

        Assert.Equal(["App", "b"], fechado.Select(l => l.Nome));
        Assert.Equal((5.0, 30L, 2), (fechado[0].Cpu, fechado[0].Memoria, fechado[0].Quantidade));
        Assert.Equal([0, 1, 1, 0], aberto.Select(l => l.Nivel));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nao_medido_fica_no_fim_em_qualquer_direcao(bool descendente)
    {
        var linhas = Montar(
            new Opcoes(Ordem: Coluna.Cpu, Descendente: descendente),
            P(1, "sem", "x", null), P(2, "pouco", "y", 1), P(3, "muito", "z", 9));

        Assert.Equal("sem", linhas[^1].Nome);
        Assert.Equal(descendente ? "muito" : "pouco", linhas[0].Nome);
        Assert.Null(linhas[^1].Cpu);
    }

    [Fact]
    public void Pesquisa_ignora_acentos_e_olha_o_fabricante()
    {
        var linhas = Montar(
            new Opcoes(Pesquisa: "informatica"),
            P(1, "a", "x", fabricante: "ACME Informática"), P(2, "b", "y", fabricante: "Outra"));

        Assert.Equal("a", Assert.Single(linhas).Nome);
    }

    [Fact]
    public void Agrupamento_junta_a_pasta_do_programa_mas_nao_o_Windows()
    {
        var a = Agrupamento.Chave(@"C:\Apps\X\a.exe", "ACME", "a.exe", false);
        var b = Agrupamento.Chave(@"C:\Apps\X\b.exe", "ACME", "b.exe", false);
        var s1 = Agrupamento.Chave(@"C:\Windows\System32\a.exe", "Microsoft", "a.exe", true);
        var s2 = Agrupamento.Chave(@"C:\Windows\System32\b.exe", "Microsoft", "b.exe", true);

        Assert.Equal(a, b);
        Assert.NotEqual(s1, s2);
    }

    [Fact]
    public void Descricao_do_Windows_exige_caminho_e_assinatura_e_nao_so_o_nome()
    {
        var microsoft = new Assinatura(EstadoAssinatura.Valida, "Microsoft Windows Publisher");
        const string Windows = @"C:\Windows";

        Assert.NotNull(DescricoesDoWindows.Obter(@"C:\Windows\System32\svchost.exe", Windows, microsoft));
        Assert.Null(DescricoesDoWindows.Obter(@"C:\Temp\svchost.exe", Windows, microsoft));
        Assert.Null(DescricoesDoWindows.Obter(
            @"C:\Windows\System32\svchost.exe", Windows, new Assinatura(EstadoAssinatura.SemAssinatura)));
    }

    [Fact]
    public void Calculos_e_formatos()
    {
        var segundo = TimeSpan.FromSeconds(1);

        Assert.Equal(25, Calculos.Cpu(segundo.Ticks, segundo, 4));
        Assert.Null(Calculos.Cpu(-1, segundo, 4));
        Assert.Null(Calculos.PorSegundo(10, TimeSpan.Zero));
        Assert.Equal("1,5 MB", Formatos.Memoria(1572864));
        Assert.Equal("8,0 Mbps", Formatos.Rede(1_000_000));
        Assert.Equal("não disponível", Formatos.Percentual(null));
    }

    [Fact]
    public void Vazamento_exige_duas_horas_de_crescimento_continuo()
    {
        var minuto = TimeSpan.FromMinutes(1);
        static Ponto Em(int m, double mb) => new(
            DateTimeOffset.UnixEpoch.AddMinutes(m), 0, 0, null, null, mb * 1048576);
        var subindo = Enumerable.Range(0, 180).Select(m => Em(m, 200 + m)).ToList();

        var achado = Analise.ProcurarVazamento(subindo, minuto);

        Assert.NotNull(achado);
        Assert.Equal(60, achado.MbPorHora, 1);
        Assert.Null(Analise.ProcurarVazamento(subindo.Take(100).ToList(), minuto));
        Assert.Null(Analise.ProcurarVazamento(Enumerable.Range(0, 180).Select(m => Em(m, 500 + m % 7)).ToList(), minuto));
        // Uma interrupção na coleta recomeça o trecho.
        Assert.Null(Analise.ProcurarVazamento(
            [.. subindo.Take(90), .. subindo.Take(90).Select((p, i) => Em(600 + i, 200 + i))], minuto));
    }

    [Fact]
    public void Resumo_conta_picos_e_consumo_constante()
    {
        var pontos = Enumerable.Range(0, 10)
            .Select(m => new Ponto(DateTimeOffset.UnixEpoch.AddMinutes(m), 3, m is 2 or 3 or 7 ? 80 : 5, 1, 2, 1))
            .ToList();

        var resumo = Analise.Resumir(pontos, 10, TimeSpan.FromMinutes(1));

        Assert.True(resumo.ConsumoConstante);
        Assert.Equal(2, resumo.Picos);
        Assert.False(Analise.Resumir(pontos, 100, TimeSpan.FromMinutes(1)).ConsumoConstante);
    }

    [Fact]
    public void Coletor_detalhado_acumula_e_zera()
    {
        var acumulador = new AcumuladorDetalhado();
        acumulador.Somar(new PacoteDetalhado([new(5, 10, 1)]));
        acumulador.Somar(new PacoteDetalhado([new(5, 20, 2)]));

        Assert.Equal((30L, 3L), acumulador.Retirar()[5]);
        Assert.Empty(acumulador.Retirar());
    }

    [Fact]
    public void Janela_de_10_s_pondera_pelo_tempo_e_descarta_o_irrelevante()
    {
        var acumulador = new AcumuladorDeHistorico();
        Fotografia Foto(double cpu) => new(
            DateTimeOffset.UnixEpoch, [P(1, "a", "x", cpu, 60L << 20), P(2, "b", "y", 0, 1)], new Totais(), false);

        Assert.Null(acumulador.Somar(Foto(10), TimeSpan.FromSeconds(2)));
        var janela = acumulador.Somar(Foto(5), TimeSpan.FromSeconds(8));

        var app = Assert.Single(janela!.Value.Aplicativos);
        Assert.Equal(6, app.Cpu!.Value, 6);
        Assert.Null(app.Rede);
    }
}
