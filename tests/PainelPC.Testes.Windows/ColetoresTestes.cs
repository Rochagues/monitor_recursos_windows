using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows;
using PainelPC.Windows.Coleta;
using Xunit.Abstractions;

namespace PainelPC.Testes.Windows;

public sealed class ColetoresTestes(ITestOutputHelper saida)
{
    private static readonly string Sistema32 = Environment.SystemDirectory;

    [Fact]
    public void Processo_atual_confere_com_o_que_o_dotNET_informa()
    {
        using var coletor = new ColetorDeProcessos();
        using var atual = Process.GetCurrentProcess();

        var lido = coletor.Ler().Single(p => p.Pid == atual.Id);

        atual.Refresh();
        Assert.Equal(atual.SessionId, lido.Sessao);
        Assert.Equal(atual.StartTime.ToFileTime(), lido.CriadoEm);
        Assert.InRange(lido.Confirmada, atual.PrivateMemorySize64 * 0.8, atual.PrivateMemorySize64 * 1.2);
        Assert.InRange(lido.ConjuntoPrivado, 1, atual.WorkingSet64 * 1.1);
        Assert.InRange(lido.TempoCpu, 1, atual.TotalProcessorTime.Ticks * 1.2);
        Assert.True(lido.BytesEs > 0);
    }

    [Fact]
    public void Fotografia_tem_dados_reais_e_coerentes()
    {
        using var monitor = new MonitorDaMaquina();
        monitor.Amostrar();
        var fim = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < fim)
        {
            // ocupa um núcleo, para haver CPU a medir
        }

        var foto = monitor.Amostrar();

        var eu = foto.Processos.Single(p => p.Pid == Environment.ProcessId);
        var cpuEsperada = 100.0 / Environment.ProcessorCount;
        saida.WriteLine($"CPU própria {eu.Cpu:N1}% (um núcleo = {cpuEsperada:N1}%), total {foto.Totais.Cpu:N1}%");
        saida.WriteLine($"Disco {foto.Totais.DiscoPorSegundo}, rede {foto.Totais.RedePorSegundo}, GPU {foto.Totais.Gpu}");
        Assert.InRange(eu.Cpu!.Value, cpuEsperada * 0.5, cpuEsperada * 2);
        Assert.InRange(foto.Totais.Cpu!.Value, cpuEsperada * 0.5, 100);
        Assert.Equal(Environment.ProcessPath, eu.Caminho, ignoreCase: true);
        Assert.NotNull(eu.NomePai);
        Assert.InRange(foto.Totais.RamUsada!.Value, 1, foto.Totais.RamTotal!.Value);
        Assert.NotNull(foto.Totais.DiscoPorSegundo);
        Assert.NotNull(foto.Totais.RedePorSegundo);
        Assert.Null(eu.DiscoPorSegundo); // sem o coletor elevado: "não disponível"
        Assert.Null(eu.RedePorSegundo);
        var svchost = foto.Processos.Where(p => p.Nome.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Contains(svchost, p => p.Servicos.Count > 0);
        Assert.Contains(svchost, p => p.Caminho is not null);
    }

    [Fact]
    public void Servicos_tarefas_e_inicializacao_sao_lidos()
    {
        var servicos = ColetorDeServicos.Listar();
        var tarefas = ColetorDeTarefas.Listar();
        var programas = ColetorDeInicializacao.Listar();

        saida.WriteLine($"{servicos.Count} serviços, {tarefas.Count} tarefas, {programas.Count} itens de inicialização");
        var rpc = servicos.Single(s => s.Nome == "RpcSs");
        Assert.Equal("Em execução", rpc.Estado);
        Assert.Equal("Automático", rpc.TipoDeInicio);
        Assert.NotNull(rpc.Pid);
        Assert.NotNull(rpc.Descricao);
        Assert.NotEmpty(tarefas);
        Assert.Contains(tarefas, t => t.Gatilhos.Length > 0 && t.Acao!.Length > 0);
    }

    [Theory]
    [InlineData(@"C:\Program Files\App\app.exe --x", null)]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --x", @"C:\Program Files\App\app.exe")]
    public void Extrai_o_executavel_da_linha_de_comando(string comando, string? esperado) =>
        Assert.Equal(esperado ?? @"C:\Program Files\App\app.exe", ColetorDeInicializacao.Executavel(comando));

    [Theory]
    [InlineData("notepad.exe")]
    [InlineData("kernel32.dll")]
    [InlineData("svchost.exe")]
    public void Arquivo_do_Windows_tem_assinatura_valida_da_Microsoft(string nome)
    {
        var assinatura = VerificadorDeAssinatura.Verificar(Path.Combine(Sistema32, nome));

        saida.WriteLine($"{nome}: {assinatura}");
        Assert.Equal(EstadoAssinatura.Valida, assinatura.Estado);
        Assert.StartsWith("Microsoft ", assinatura.Assinante);
    }

    [Fact]
    public void Arquivo_compilado_aqui_nao_tem_assinatura()
    {
        var assinatura = VerificadorDeAssinatura.Verificar(typeof(Processo).Assembly.Location);

        Assert.Equal(EstadoAssinatura.SemAssinatura, assinatura.Estado);
    }

    [Fact]
    public async Task Coletor_elevado_mede_disco_e_rede_deste_processo()
    {
        using var identidade = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator))
        {
            saida.WriteLine("IGNORADO: exige um terminal de administrador (a integração contínua tem).");
            return;
        }

        await using var coleta = new ColetaDetalhada();
        await coleta.IniciarAsync(
            Path.Combine(AppContext.BaseDirectory, "PainelPC.Elevado.exe"), TimeSpan.FromSeconds(30));
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.True(coleta.Ativa, coleta.Erro);
        coleta.Retirar();

        const int Bytes = 8 * 1024 * 1024;
        var arquivo = Path.Combine(Path.GetTempPath(), $"painelpc-{Guid.NewGuid():N}.bin");
        try
        {
            using (var destino = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                destino.Write(new byte[Bytes]);
                destino.Flush(flushToDisk: true);
            }

            using var ouvinte = new TcpListener(IPAddress.Loopback, 0);
            ouvinte.Start();
            using var cliente = new TcpClient();
            var aceitar = ouvinte.AcceptTcpClientAsync();
            await cliente.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)ouvinte.LocalEndpoint).Port);
            using var servidor = await aceitar;
            var receber = servidor.GetStream().ReadExactlyAsync(new byte[Bytes]).AsTask();
            await cliente.GetStream().WriteAsync(new byte[Bytes]);
            await receber;

            await Task.Delay(TimeSpan.FromSeconds(6));
            var consumo = coleta.Retirar()!;
            var eu = consumo.GetValueOrDefault(Environment.ProcessId);
            saida.WriteLine($"Disco {eu.Disco:N0} bytes, rede {eu.Rede:N0} bytes, erro: {coleta.Erro}");
            Assert.True(eu.Disco >= Bytes / 2, $"disco: {eu.Disco}; erro: {coleta.Erro}");
            Assert.True(eu.Rede >= Bytes, $"rede: {eu.Rede}; erro: {coleta.Erro}");
        }
        finally
        {
            File.Delete(arquivo);
        }
    }
}
