using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;

namespace PainelPC.App.Modelos;

public sealed record PontoDoGrafico(DateTimeOffset Instante, double? Valor);

public sealed class VisaoGeralViewModel(Secao secao) : PaginaViewModel(secao)
{
    private const int PontosNoGrafico = 90;
    private readonly Queue<PontoDoGrafico> _cpu = new();
    private readonly Queue<PontoDoGrafico> _ram = new();

    public IReadOnlyList<Detalhe> Totais { get; private set; } = [new("Máquina", "Coletando…")];

    public IReadOnlyList<Detalhe> MaisCpu { get; private set; } = [];

    public IReadOnlyList<Detalhe> MaisMemoria { get; private set; } = [];

    public IReadOnlyList<PontoDoGrafico> Cpu { get; private set; } = [];

    public IReadOnlyList<PontoDoGrafico> Ram { get; private set; } = [];

    /// <summary>Guarda o gráfico mesmo com a tela fechada.</summary>
    public void Registrar(Fotografia foto)
    {
        var t = foto.Totais;
        Enfileirar(_cpu, new(foto.Instante, t.Cpu));
        Enfileirar(_ram, new(foto.Instante, t.RamTotal > 0 ? 100.0 * t.RamUsada / t.RamTotal : null));
    }

    public override void Receber(Fotografia foto)
    {
        var t = foto.Totais;
        Totais =
        [
            new("CPU", Formatos.Percentual(t.Cpu)),
            new("Memória em uso", $"{Formatos.MemoriaGrande(t.RamUsada)} de {Formatos.MemoriaGrande(t.RamTotal)}"),
            new("Disco", $"{Formatos.Percentual(t.DiscoAtivo)} ativo · {Formatos.Disco(t.DiscoPorSegundo)}"),
            new("Rede (placas físicas)", Formatos.Rede(t.RedePorSegundo)),
            new("GPU", Formatos.Percentual(t.Gpu)),
            new("Espaço livre no disco do sistema", Formatos.MemoriaGrande(t.EspacoLivre)),
        ];
        var apps = MontadorDeLinhas.Montar(foto.Processos, new Opcoes(), new HashSet<string>());
        MaisCpu = apps.Where(a => a.Cpu is not null).Take(5)
            .Select(a => new Detalhe(a.Nome, Formatos.Percentual(a.Cpu))).ToList();
        MaisMemoria = apps.OrderByDescending(a => a.Memoria).Take(5)
            .Select(a => new Detalhe(a.Nome, Formatos.Memoria(a.Memoria))).ToList();
        Cpu = [.. _cpu];
        Ram = [.. _ram];
        OnPropertyChanged(string.Empty);
    }

    private static void Enfileirar(Queue<PontoDoGrafico> fila, PontoDoGrafico ponto)
    {
        fila.Enqueue(ponto);
        while (fila.Count > PontosNoGrafico)
        {
            fila.Dequeue();
        }
    }
}
