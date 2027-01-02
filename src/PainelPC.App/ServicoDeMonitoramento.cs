using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;
using PainelPC.Core.Monitoramento;
using PainelPC.Data;
using PainelPC.Windows;

namespace PainelPC.App;

internal sealed class CacheDeAssinaturas(CacheDeAssinaturasEmBanco banco) : ICacheDeAssinaturas
{
    public Assinatura? Obter(string caminho, long tamanho, DateTime modificadoEm) =>
        banco.Obter(caminho, tamanho, modificadoEm);

    public void Guardar(
        string caminho, long tamanho, DateTime modificadoEm, Assinatura assinatura, string? fabricante, string? versao) =>
        banco.Guardar(caminho, tamanho, modificadoEm, assinatura, fabricante, versao);
}

/// <summary>Amostra em segundo plano (2 s com a janela aberta, 10 s minimizada) e grava o histórico.</summary>
public sealed class ServicoDeMonitoramento : IAsyncDisposable
{
    public static readonly TimeSpan IntervaloAberto = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan IntervaloMinimizado = TimeSpan.FromSeconds(10);

    private readonly MonitorDaMaquina _monitor;
    private readonly AcumuladorDeHistorico _acumulador = new();
    private readonly ColetaDetalhada _detalhada = new();
    private readonly ILogger _log;
    private readonly CancellationTokenSource _fim = new();
    private readonly SemaphoreSlim _acordar = new(0, 1);
    private Task? _laco;
    private volatile bool _minimizado;

    public ServicoDeMonitoramento(BancoDeDados banco, ILogger log)
    {
        Historico = new HistoricoRepositorio(banco);
        _monitor = new MonitorDaMaquina(new CacheDeAssinaturas(new CacheDeAssinaturasEmBanco(banco)));
        _log = log;
    }

    public HistoricoRepositorio Historico { get; }

    /// <summary>Disparado fora da thread da interface.</summary>
    public event Action<Fotografia>? Amostrado;

    public bool ColetaDetalhadaAtiva => _detalhada.Ativa;

    public int? PidDoColetor => _detalhada.PidDoColetor;

    public string? ErroDaColetaDetalhada => _detalhada.Erro;

    public bool Minimizado
    {
        set
        {
            _minimizado = value;
            if (!value && _acordar.CurrentCount == 0)
            {
                _acordar.Release(); // atualiza já ao restaurar a janela
            }
        }
    }

    public Task AtivarColetaDetalhadaAsync() => _detalhada.IniciarAsync(
        Path.Combine(AppContext.BaseDirectory, "PainelPC.Elevado.exe"), TimeSpan.FromSeconds(30));

    public void Iniciar() => _laco = Task.Run(ExecutarAsync);

    private async Task ExecutarAsync()
    {
        var anterior = 0L;
        var ultimaConsolidacao = 0L;
        var ultimoExpurgo = 0L;
        while (!_fim.IsCancellationRequested)
        {
            try
            {
                var foto = _monitor.Amostrar(_detalhada.Retirar());
                var agora = Stopwatch.GetTimestamp();
                var duracao = anterior == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(anterior, agora);
                anterior = agora;
                Amostrado?.Invoke(foto);

                if (_acumulador.Somar(foto, duracao) is { } janela)
                {
                    Historico.Gravar(foto.Instante, janela.Aplicativos, janela.Sistema);
                }

                if (ultimaConsolidacao == 0 || Stopwatch.GetElapsedTime(ultimaConsolidacao) >= TimeSpan.FromMinutes(1))
                {
                    Historico.Consolidar(foto.Instante);
                    ultimaConsolidacao = agora;
                }

                if (ultimoExpurgo == 0 || Stopwatch.GetElapsedTime(ultimoExpurgo) >= TimeSpan.FromHours(1))
                {
                    Historico.Expurgar(foto.Instante);
                    ultimoExpurgo = agora;
                }
            }
            catch (Exception e)
            {
                // Uma amostra perdida não encerra o monitoramento.
                _log.LogError(e, "Falha ao amostrar");
            }

            try
            {
                // A segunda leitura vem logo, para a tela não esperar pelas taxas.
                var espera = anterior != 0 && _minimizado ? IntervaloMinimizado : IntervaloAberto;
                await _acordar.WaitAsync(espera, _fim.Token);
                if (Stopwatch.GetElapsedTime(anterior) < TimeSpan.FromSeconds(1))
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), _fim.Token);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _fim.CancelAsync();
        if (_laco is not null)
        {
            await _laco.ConfigureAwait(false);
        }

        await _detalhada.DisposeAsync().ConfigureAwait(false);
        _monitor.Dispose();
        _fim.Dispose();
        _acordar.Dispose();
    }
}
