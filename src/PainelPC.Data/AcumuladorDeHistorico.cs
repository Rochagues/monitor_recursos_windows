using PainelPC.Core.Monitoramento;

namespace PainelPC.Data;

/// <summary>
/// Junta as fotografias em janelas de 10 s, por aplicativo, ponderando pelo tempo de cada uma.
/// Só guarda aplicativos com consumo relevante, para o banco não crescer sem necessidade.
/// </summary>
public sealed class AcumuladorDeHistorico
{
    public static readonly TimeSpan Janela = TimeSpan.FromSeconds(10);

    public const double CpuRelevante = 0.5;
    public const long MemoriaRelevante = 50L * 1024 * 1024;
    public const double BytesRelevantes = 100 * 1024;

    private readonly Dictionary<string, Soma> _apps = new(StringComparer.Ordinal);
    private Soma _sistema = new();
    private Totais _ultimoTotal = new();
    private TimeSpan _acumulado;

    /// <returns>A janela pronta para gravar, ou nulo enquanto ela não se completa.</returns>
    public (IReadOnlyList<AmostraDeApp> Aplicativos, AmostraDeSistema Sistema)? Somar(
        Fotografia foto, TimeSpan duracao)
    {
        if (duracao <= TimeSpan.Zero)
        {
            return null;
        }

        var segundos = duracao.TotalSeconds;
        foreach (var grupo in foto.Processos.GroupBy(p => p.ChaveDoGrupo, StringComparer.Ordinal))
        {
            var primeiro = grupo.First();
            if (!_apps.TryGetValue(grupo.Key, out var soma))
            {
                _apps[grupo.Key] = soma = new Soma();
            }

            soma.Nome = primeiro.NomeDoGrupo;
            soma.Fabricante = primeiro.Fabricante;
            soma.Pasta = primeiro.Caminho is { } c && c.LastIndexOf('\\') > 0 ? c[..c.LastIndexOf('\\')] : null;
            soma.Cpu.Somar(MontadorDeLinhas.Somar(grupo.Select(p => p.Cpu)), segundos);
            soma.Confirmada.Somar(MontadorDeLinhas.Somar(grupo.Select(p => (double?)p.Confirmada)), segundos);
            soma.Conjunto.Somar(MontadorDeLinhas.Somar(grupo.Select(p => (double?)p.ConjuntoPrivado)), segundos);
            soma.Es.Somar(MontadorDeLinhas.Somar(grupo.Select(p => p.EsPorSegundo)), segundos);
            soma.Disco.Somar(MontadorDeLinhas.Somar(grupo.Select(p => p.DiscoPorSegundo)), segundos);
            soma.Rede.Somar(MontadorDeLinhas.Somar(grupo.Select(p => p.RedePorSegundo)), segundos);
            soma.Gpu.Somar(MontadorDeLinhas.Somar(grupo.Select(p => p.Gpu)), segundos);
        }

        _ultimoTotal = foto.Totais;
        _sistema.Cpu.Somar(foto.Totais.Cpu, segundos);
        _sistema.Confirmada.Somar(foto.Totais.RamUsada, segundos);
        _sistema.Es.Somar(MontadorDeLinhas.Somar(foto.Processos.Select(p => p.EsPorSegundo)), segundos);
        _sistema.Disco.Somar(foto.Totais.DiscoPorSegundo, segundos);
        _sistema.Rede.Somar(foto.Totais.RedePorSegundo, segundos);
        _sistema.Gpu.Somar(foto.Totais.Gpu, segundos);
        _acumulado += duracao;

        // Folga de meio segundo para o atraso normal do temporizador.
        return _acumulado >= Janela - TimeSpan.FromMilliseconds(500) ? Retirar() : null;
    }

    private (IReadOnlyList<AmostraDeApp>, AmostraDeSistema) Retirar()
    {
        var apps = _apps
            .Select(p => new AmostraDeApp(
                p.Key, p.Value.Nome, p.Value.Fabricante, p.Value.Pasta,
                p.Value.Cpu.Valor, (long?)p.Value.Confirmada.Valor, (long?)p.Value.Conjunto.Valor,
                p.Value.Es.Valor, p.Value.Disco.Valor, p.Value.Rede.Valor, p.Value.Gpu.Valor))
            .Where(Relevante)
            .ToList();
        var sistema = new AmostraDeSistema(
            _sistema.Cpu.Valor, (long?)_sistema.Confirmada.Valor, _ultimoTotal.RamTotal, _sistema.Es.Valor,
            _sistema.Disco.Valor, _sistema.Rede.Valor, _sistema.Gpu.Valor,
            _ultimoTotal.DiscoFila, _ultimoTotal.DiscoLatenciaMs, _ultimoTotal.EspacoLivre);
        _apps.Clear();
        _sistema = new Soma();
        _acumulado = TimeSpan.Zero;
        return (apps, sistema);
    }

    private static bool Relevante(AmostraDeApp a) =>
        a.Cpu >= CpuRelevante || a.ConjuntoPrivado >= MemoriaRelevante || a.Es >= BytesRelevantes
        || a.Disco >= BytesRelevantes || a.Rede >= BytesRelevantes || a.Gpu >= 1;

    private sealed class Soma
    {
        public string Nome = "";
        public string? Fabricante;
        public string? Pasta;
        public Media Cpu, Confirmada, Conjunto, Es, Disco, Rede, Gpu;
    }

    private struct Media
    {
        private double _soma;
        private double _peso;

        public void Somar(double? valor, double peso)
        {
            if (valor is not null)
            {
                _soma += valor.Value * peso;
                _peso += peso;
            }
        }

        public readonly double? Valor => _peso > 0 ? _soma / _peso : null;
    }
}
