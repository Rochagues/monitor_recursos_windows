using System.Collections.Concurrent;
using System.Diagnostics;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows.Coleta;

namespace PainelPC.Windows;

/// <summary>Guarda assinaturas já verificadas, para não refazer o trabalho a cada execução.</summary>
public interface ICacheDeAssinaturas
{
    Assinatura? Obter(string caminho, long tamanho, DateTime modificadoEm);

    void Guardar(string caminho, long tamanho, DateTime modificadoEm, Assinatura assinatura, string? fabricante, string? versao);
}

/// <summary>
/// Junta as leituras em uma fotografia da máquina. Use de uma única thread.
/// As assinaturas são verificadas em segundo plano, uma por vez.
/// </summary>
public sealed class MonitorDaMaquina : IDisposable
{
    private sealed record Executavel(string? Descricao, string? Fabricante, string? Versao, long Tamanho, DateTime Modificado);

    private readonly ColetorDeProcessos _processos = new();
    private readonly ColetorDeTotais _totais = new();
    private readonly LocalizadorDeCaminhos _caminhos = new();
    private readonly ICacheDeAssinaturas? _cache;
    private readonly string _windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private readonly int _processadores = Environment.ProcessorCount;

    private readonly Dictionary<(int, long), string?> _caminhoPorProcesso = [];
    private readonly Dictionary<string, Executavel> _executaveis = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Assinatura> _assinaturas = new(StringComparer.OrdinalIgnoreCase);
    private readonly BlockingCollection<(string Caminho, Executavel Info)> _fila = [];
    private readonly Thread _verificador;

    private Dictionary<(int, long), ProcessoBruto> _anteriores = [];
    private Dictionary<int, List<string>> _servicos = [];
    private long _instanteAnterior;
    private long _servicosLidosEm;

    public MonitorDaMaquina(ICacheDeAssinaturas? cache = null)
    {
        _cache = cache;
        _verificador = new Thread(VerificarAssinaturas)
        {
            IsBackground = true,
            Name = "Assinaturas",
            Priority = ThreadPriority.BelowNormal,
        };
        _verificador.Start();
    }

    /// <param name="detalhado">Bytes de disco e rede por PID desde a última chamada, ou nulo sem o coletor elevado.</param>
    public Fotografia Amostrar(IReadOnlyDictionary<int, (long Disco, long Rede)>? detalhado = null)
    {
        var agora = Stopwatch.GetTimestamp();
        var intervalo = _instanteAnterior == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(_instanteAnterior, agora);
        _instanteAnterior = agora;

        // A lista de serviços muda pouco: relida a cada 10 s.
        if (_servicosLidosEm == 0 || Stopwatch.GetElapsedTime(_servicosLidosEm, agora) >= TimeSpan.FromSeconds(10))
        {
            _servicos = ColetorDeServicos.PorProcesso();
            _servicosLidosEm = agora;
        }

        var brutos = _processos.Ler();
        var (totais, gpu) = _totais.Ler(intervalo);
        var janelas = Janelas.ProcessosComJanela();
        var porPid = brutos.ToDictionary(p => p.Pid);
        var atuais = new Dictionary<(int, long), ProcessoBruto>(brutos.Count);
        var lista = new List<Processo>(brutos.Count);

        foreach (var bruto in brutos)
        {
            var id = (bruto.Pid, bruto.CriadoEm);
            atuais[id] = bruto;
            if (!_caminhoPorProcesso.TryGetValue(id, out var caminho))
            {
                _caminhoPorProcesso[id] = caminho = _caminhos.Caminho(bruto.Pid);
            }

            var executavel = caminho is null ? null : Info(caminho);
            var assinatura = caminho is null
                ? Assinatura.NaoDisponivel
                : _assinaturas.GetValueOrDefault(caminho, Assinatura.Verificando);
            var doWindows = Agrupamento.EstaNaPasta(caminho, _windows);
            var conhecida = DescricoesDoWindows.Obter(caminho, _windows, assinatura);

            // O pai só vale se nasceu antes do filho: o Windows reaproveita números de processo.
            var pai = porPid.TryGetValue(bruto.PidPai, out var p) && p.CriadoEm <= bruto.CriadoEm ? p : null;

            _anteriores.TryGetValue(id, out var antes);
            var medido = antes is not null && intervalo > TimeSpan.Zero;
            var extra = detalhado is not null && intervalo > TimeSpan.Zero ? detalhado.GetValueOrDefault(bruto.Pid) : default;
            var temDetalhe = detalhado is not null && intervalo > TimeSpan.Zero;

            var nomeDoGrupo = !string.IsNullOrWhiteSpace(executavel?.Descricao) ? executavel.Descricao : bruto.Nome;
            lista.Add(new Processo
            {
                Pid = bruto.Pid,
                Nome = bruto.Nome,
                PidPai = bruto.PidPai,
                NomePai = pai?.Nome,
                CriadoEm = bruto.CriadoEm > 0 ? DateTimeOffset.FromFileTime(bruto.CriadoEm) : null,
                Caminho = caminho,
                Descricao = conhecida ?? executavel?.Descricao,
                OrigemDaDescricao = conhecida is not null ? "PainelPC"
                    : executavel?.Descricao is not null ? "informada pelo fabricante" : null,
                Fabricante = executavel?.Fabricante,
                Assinatura = assinatura,
                Servicos = _servicos.TryGetValue(bruto.Pid, out var s) ? s : [],
                TemJanela = janelas.Contains(bruto.Pid),
                DoWindows = doWindows,
                Cpu = medido ? Calculos.Cpu(bruto.TempoCpu - antes!.TempoCpu, intervalo, _processadores) : null,
                ConjuntoPrivado = bruto.ConjuntoPrivado,
                Confirmada = bruto.Confirmada,
                EsPorSegundo = medido ? Calculos.PorSegundo(bruto.BytesEs - antes!.BytesEs, intervalo) : null,
                DiscoPorSegundo = temDetalhe ? Calculos.PorSegundo(extra.Disco, intervalo) : null,
                RedePorSegundo = temDetalhe ? Calculos.PorSegundo(extra.Rede, intervalo) : null,
                Gpu = gpu is null ? null : gpu.GetValueOrDefault(bruto.Pid),
                ChaveDoGrupo = Agrupamento.Chave(caminho, executavel?.Fabricante, bruto.Nome, doWindows),
                NomeDoGrupo = nomeDoGrupo,
            });
        }

        foreach (var id in _caminhoPorProcesso.Keys.Where(k => !atuais.ContainsKey(k)).ToList())
        {
            _caminhoPorProcesso.Remove(id);
        }

        _anteriores = atuais;
        return new Fotografia(DateTimeOffset.Now, lista, totais, detalhado is not null);
    }

    private Executavel Info(string caminho)
    {
        if (_executaveis.TryGetValue(caminho, out var info))
        {
            return info;
        }

        try
        {
            var arquivo = new FileInfo(caminho);
            var versao = FileVersionInfo.GetVersionInfo(caminho);
            info = new Executavel(
                Limpo(versao.FileDescription), Limpo(versao.CompanyName), Limpo(versao.FileVersion),
                arquivo.Length, arquivo.LastWriteTimeUtc);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            info = new Executavel(null, null, null, -1, default);
        }

        _executaveis[caminho] = info;
        if (info.Tamanho < 0)
        {
            _assinaturas[caminho] = Assinatura.NaoDisponivel;
        }
        else
        {
            _fila.Add((caminho, info));
        }

        return info;
    }

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private void VerificarAssinaturas()
    {
        foreach (var (caminho, info) in _fila.GetConsumingEnumerable())
        {
            Assinatura? assinatura = null;
            try
            {
                assinatura = _cache?.Obter(caminho, info.Tamanho, info.Modificado);
                if (assinatura is null)
                {
                    assinatura = VerificadorDeAssinatura.Verificar(caminho);
                    _cache?.Guardar(caminho, info.Tamanho, info.Modificado, assinatura, info.Fabricante, info.Versao);
                }
            }
            catch (Exception e)
            {
                // Uma falha (no cache ou em um arquivo estranho) não pode derrubar o aplicativo.
                Trace.TraceWarning($"Assinatura de {caminho}: {e.Message}");
            }

            _assinaturas[caminho] = assinatura ?? Assinatura.NaoDisponivel;
        }
    }

    public void Dispose()
    {
        _fila.CompleteAdding();
        _verificador.Join(TimeSpan.FromSeconds(5));
        _processos.Dispose();
        _totais.Dispose();
    }
}
