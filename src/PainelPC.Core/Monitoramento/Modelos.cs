namespace PainelPC.Core.Monitoramento;

/// <summary>Dados de um processo como o Windows os informa, sem cálculo de taxas.</summary>
public sealed record ProcessoBruto(
    int Pid,
    int PidPai,
    string Nome,
    long CriadoEm,          // FILETIME (UTC); 0 quando o Windows não informa
    long TempoCpu,          // unidades de 100 ns (núcleo + usuário)
    long ConjuntoPrivado,   // bytes; a coluna "Memória" do Gerenciador de Tarefas
    long Confirmada,        // bytes; "Tamanho de confirmação"
    long BytesEs,           // leitura + gravação + outras operações
    int Threads,
    int Handles,
    int Sessao);

public enum EstadoAssinatura
{
    Verificando,
    Valida,
    SemAssinatura,
    Invalida,
    NaoDisponivel,
}

public sealed record Assinatura(EstadoAssinatura Estado, string? Assinante = null, bool PorCatalogo = false)
{
    public static Assinatura Verificando { get; } = new(EstadoAssinatura.Verificando);

    public static Assinatura NaoDisponivel { get; } = new(EstadoAssinatura.NaoDisponivel);

    public string Texto => Estado switch
    {
        EstadoAssinatura.Verificando => "Verificando…",
        EstadoAssinatura.Valida => $"Válida: {Assinante ?? "assinante não informado"}",
        EstadoAssinatura.SemAssinatura => "Sem assinatura",
        EstadoAssinatura.Invalida => $"Inválida ou não confiável{(Assinante is null ? "" : $": {Assinante}")}",
        _ => Formatos.NaoDisponivel,
    };
}

/// <summary>Um processo já com as taxas do intervalo. Nulo significa "não foi possível medir".</summary>
public sealed record Processo
{
    public required int Pid { get; init; }
    public required string Nome { get; init; }
    public int PidPai { get; init; }
    public string? NomePai { get; init; }
    public DateTimeOffset? CriadoEm { get; init; }
    public string? Caminho { get; init; }
    public string? Descricao { get; init; }
    public string? OrigemDaDescricao { get; init; }
    public string? Fabricante { get; init; }
    public Assinatura Assinatura { get; init; } = Assinatura.NaoDisponivel;
    public IReadOnlyList<string> Servicos { get; init; } = [];
    public bool TemJanela { get; init; }
    public bool DoWindows { get; init; }
    public double? Cpu { get; init; }
    public long? ConjuntoPrivado { get; init; }
    public long? Confirmada { get; init; }
    public double? EsPorSegundo { get; init; }
    public double? DiscoPorSegundo { get; init; }
    public double? RedePorSegundo { get; init; }
    public double? Gpu { get; init; }
    public required string ChaveDoGrupo { get; init; }
    public required string NomeDoGrupo { get; init; }
}

public sealed record Totais
{
    public double? Cpu { get; init; }
    public long? RamUsada { get; init; }
    public long? RamTotal { get; init; }
    public double? DiscoPorSegundo { get; init; }
    public double? DiscoAtivo { get; init; }
    public double? DiscoFila { get; init; }
    public double? DiscoLatenciaMs { get; init; }
    public double? RedePorSegundo { get; init; }
    public double? Gpu { get; init; }
    public long? EspacoLivre { get; init; }
}

public sealed record Fotografia(
    DateTimeOffset Instante,
    IReadOnlyList<Processo> Processos,
    Totais Totais,
    bool Detalhado);

public static class Calculos
{
    /// <summary>Percentual da capacidade total da máquina usado no intervalo.</summary>
    public static double? Cpu(long deltaTempoCpu, TimeSpan intervalo, int processadores)
    {
        if (deltaTempoCpu < 0 || intervalo <= TimeSpan.Zero || processadores <= 0)
        {
            return null;
        }

        return Math.Clamp(100.0 * deltaTempoCpu / (intervalo.Ticks * (double)processadores), 0, 100);
    }

    /// <summary>Taxa por segundo; nula quando o contador reiniciou ou não houve intervalo.</summary>
    public static double? PorSegundo(long delta, TimeSpan intervalo) =>
        delta < 0 || intervalo <= TimeSpan.Zero ? null : delta / intervalo.TotalSeconds;
}
