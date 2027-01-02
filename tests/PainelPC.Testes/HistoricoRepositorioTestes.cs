using PainelPC.Core.Monitoramento;
using PainelPC.Data;

namespace PainelPC.Testes;

public sealed class HistoricoRepositorioTestes : IDisposable
{
    private static readonly DateTimeOffset Inicio = new(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly AmostraDeSistema Sistema = new(10, 100, 200, 0, 0, null, null, null, null, 1);

    private readonly PastaTemporaria _pasta = new();
    private readonly BancoDeDados _banco;
    private readonly HistoricoRepositorio _historico;

    public HistoricoRepositorioTestes()
    {
        _banco = new BancoDeDados(Path.Combine(_pasta.Caminho, "h.db"));
        _banco.Inicializar();
        _historico = new HistoricoRepositorio(_banco);
    }

    public void Dispose() => _pasta.Dispose();

    private static AmostraDeApp App(double cpu) => new("k", "App", null, null, cpu, 500, 400, 0, null, null, null);

    [Fact]
    public void Consolida_minutos_completos_uma_unica_vez()
    {
        _historico.Gravar(Inicio, [App(2)], Sistema);
        _historico.Gravar(Inicio.AddSeconds(10), [App(4)], Sistema);
        _historico.Gravar(Inicio.AddSeconds(70), [App(8)], Sistema); // minuto ainda aberto

        _historico.Consolidar(Inicio.AddSeconds(75));
        _historico.Consolidar(Inicio.AddSeconds(80));

        var app = Assert.Single(_historico.Aplicativos(Inicio.AddMinutes(-1), Inicio.AddMinutes(2)));
        var ponto = Assert.Single(app.Pontos);
        Assert.Equal((3.0, 4.0, 400.0), (ponto.CpuMedia, ponto.CpuMaxima, ponto.MemoriaMedia));
        Assert.Equal(2, _historico.Sistema(Inicio.AddMinutes(-1)).Count);
    }

    [Fact]
    public void Periodo_longo_usa_as_horas()
    {
        _historico.Gravar(Inicio, [App(2)], Sistema);
        _historico.Consolidar(Inicio.AddHours(2));

        var app = Assert.Single(_historico.Aplicativos(Inicio.AddDays(-7), Inicio.AddHours(2)));

        Assert.Equal(2.0, Assert.Single(app.Pontos).CpuMedia);
    }

    [Fact]
    public void Expurgo_respeita_a_retencao()
    {
        _historico.Gravar(Inicio, [App(2)], Sistema);
        _historico.Consolidar(Inicio.AddHours(2));

        _historico.Expurgar(Inicio.AddDays(31));

        Assert.Empty(_historico.Sistema(Inicio.AddDays(-1)));
        Assert.Single(_historico.Aplicativos(Inicio.AddDays(-40), Inicio.AddDays(31))); // resumo por hora permanece
    }

    [Fact]
    public void Cache_de_assinaturas_vale_por_7_dias()
    {
        var relogio = new Relogio { Agora = Inicio };
        var cache = new CacheDeAssinaturasEmBanco(_banco, relogio);
        var data = new DateTime(2029, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var assinatura = new Assinatura(EstadoAssinatura.Valida, "ACME", true);

        cache.Guardar(@"C:\a.exe", 10, data, assinatura, "ACME", "1.0");

        Assert.Equal(assinatura, cache.Obter(@"C:\a.exe", 10, data));
        Assert.Null(cache.Obter(@"C:\a.exe", 11, data));
        relogio.Agora = Inicio.AddDays(8);
        Assert.Null(cache.Obter(@"C:\a.exe", 10, data));
    }

    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; }

        public override DateTimeOffset GetUtcNow() => Agora;
    }
}
