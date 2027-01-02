namespace PainelPC.Core.Historico;

/// <summary>Um intervalo consolidado de um aplicativo.</summary>
public sealed record Ponto(
    DateTimeOffset Instante,
    double? CpuMedia,
    double? CpuMaxima,
    double? MemoriaMedia,       // conjunto privado, em bytes
    double? MemoriaMaxima,
    double? ConfirmadaMedia);

public sealed record Vazamento(double MbPorHora, double R2, double CrescimentoMb, TimeSpan Duracao);

public sealed record Resumo(
    double? CpuMedia,
    double? CpuMaxima,
    double? MemoriaMedia,
    double? MemoriaMaxima,
    double Presenca,            // fração do período coletado em que o aplicativo apareceu
    bool ConsumoConstante,
    int Picos,
    Vazamento? PossivelVazamento);

public static class Analise
{
    // Limites heurísticos, mostrados na tela.
    public const double CpuConstante = 2.0;
    public const double FracaoConstante = 0.8;
    public const double CpuDePico = 25.0;
    public const double MbPorHoraMinimo = 10.0;
    public const double R2Minimo = 0.8;
    public const double CrescimentoMinimoMb = 100.0;
    public static readonly TimeSpan DuracaoMinima = TimeSpan.FromHours(2);

    /// <param name="pontos">Pontos do aplicativo, em ordem de tempo.</param>
    /// <param name="intervalosColetados">Quantos intervalos o PainelPC coletou no período.</param>
    /// <param name="intervalo">Duração de cada intervalo.</param>
    public static Resumo Resumir(IReadOnlyList<Ponto> pontos, int intervalosColetados, TimeSpan intervalo)
    {
        var total = Math.Max(intervalosColetados, pontos.Count);
        var presenca = total == 0 ? 0 : pontos.Count / (double)total;
        var constantes = pontos.Count(p => p.CpuMedia >= CpuConstante);
        return new Resumo(
            Media(pontos.Select(p => p.CpuMedia)),
            pontos.Select(p => p.CpuMaxima).Max(),
            Media(pontos.Select(p => p.MemoriaMedia)),
            pontos.Select(p => p.MemoriaMaxima).Max(),
            presenca,
            total > 0 && constantes / (double)total >= FracaoConstante,
            ContarPicos(pontos),
            ProcurarVazamento(pontos, intervalo));
    }

    /// <summary>Um pico é uma sequência de intervalos com CPU máxima alta.</summary>
    private static int ContarPicos(IReadOnlyList<Ponto> pontos)
    {
        var picos = 0;
        var dentro = false;
        foreach (var ponto in pontos)
        {
            var alto = ponto.CpuMaxima >= CpuDePico;
            if (alto && !dentro)
            {
                picos++;
            }

            dentro = alto;
        }

        return picos;
    }

    /// <summary>
    /// Regressão linear da memória confirmada no trecho contínuo mais recente. É um indício,
    /// não uma prova: um programa em uso também pode crescer.
    /// </summary>
    public static Vazamento? ProcurarVazamento(IReadOnlyList<Ponto> pontos, TimeSpan intervalo)
    {
        var trecho = new List<(DateTimeOffset Instante, double Mb)>();
        DateTimeOffset? anterior = null;
        foreach (var ponto in pontos)
        {
            if (ponto.ConfirmadaMedia is not { } bytes)
            {
                continue;
            }

            // Uma falha maior que três intervalos (no mínimo 5 min) recomeça o trecho.
            var tolerancia = TimeSpan.FromTicks(Math.Max(intervalo.Ticks * 3, TimeSpan.FromMinutes(5).Ticks));
            if (anterior is { } a && ponto.Instante - a > tolerancia)
            {
                trecho.Clear();
            }

            trecho.Add((ponto.Instante, bytes / 1048576.0));
            anterior = ponto.Instante;
        }

        if (trecho.Count < 3 || trecho[^1].Instante - trecho[0].Instante < DuracaoMinima)
        {
            return null;
        }

        var inicio = trecho[0].Instante;
        var mediaX = trecho.Average(t => (t.Instante - inicio).TotalHours);
        var mediaY = trecho.Average(t => t.Mb);
        double sxy = 0, sxx = 0, syy = 0;
        foreach (var (instante, mb) in trecho)
        {
            var dx = (instante - inicio).TotalHours - mediaX;
            var dy = mb - mediaY;
            sxy += dx * dy;
            sxx += dx * dx;
            syy += dy * dy;
        }

        if (sxx <= 0 || syy <= 0)
        {
            return null;
        }

        var inclinacao = sxy / sxx;
        var r2 = sxy * sxy / (sxx * syy);
        var duracao = trecho[^1].Instante - inicio;
        var crescimento = inclinacao * duracao.TotalHours;
        return inclinacao >= MbPorHoraMinimo && r2 >= R2Minimo && crescimento >= CrescimentoMinimoMb
            ? new Vazamento(inclinacao, r2, crescimento, duracao)
            : null;
    }

    private static double? Media(IEnumerable<double?> valores)
    {
        var medidos = valores.Where(v => v is not null).Select(v => v!.Value).ToList();
        return medidos.Count == 0 ? null : medidos.Average();
    }
}
