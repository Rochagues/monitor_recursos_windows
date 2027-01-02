using System.Globalization;

namespace PainelPC.Core.Monitoramento;

public enum Coluna
{
    Nome, Pid, Cpu, Memoria, Confirmada, Es, Disco, Rede, Gpu, Fabricante, Assinatura,
}

public enum Filtro
{
    Todos, ComJanela, DoWindows, ForaDoWindows, SemAssinaturaValida, ComServicos, ConsumindoAgora,
}

public sealed record Opcoes(
    string Pesquisa = "",
    Filtro Filtro = Filtro.Todos,
    bool Agrupar = true,
    Coluna Ordem = Coluna.Cpu,
    bool Descendente = true);

/// <summary>Uma linha da grade: um processo ou um grupo de processos do mesmo aplicativo.</summary>
public sealed record Linha
{
    public required string Chave { get; init; }
    public required string Nome { get; init; }
    public int Nivel { get; init; }
    public bool EhGrupo { get; init; }
    public bool Expandido { get; init; }
    public int Quantidade { get; init; } = 1;

    /// <summary>O processo da linha; em grupos, o mais antigo (normalmente o principal).</summary>
    public required Processo Processo { get; init; }

    public double? Cpu { get; init; }
    public long? Memoria { get; init; }
    public long? Confirmada { get; init; }
    public double? Es { get; init; }
    public double? Disco { get; init; }
    public double? Rede { get; init; }
    public double? Gpu { get; init; }
}

public static class MontadorDeLinhas
{
    private static readonly CompareInfo Comparador = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    public static IReadOnlyList<Linha> Montar(
        IReadOnlyList<Processo> processos, Opcoes opcoes, IReadOnlySet<string> expandidos)
    {
        var visiveis = processos.Where(p => Passa(p, opcoes.Filtro) && Contem(p, opcoes.Pesquisa)).ToList();

        if (!opcoes.Agrupar)
        {
            return Ordenar(visiveis.Select(p => DeProcesso(p, 0)), opcoes);
        }

        var grupos = visiveis.GroupBy(p => p.ChaveDoGrupo, StringComparer.Ordinal).Select(grupo =>
        {
            var itens = grupo.ToList();
            return itens.Count == 1
                ? (Linha: DeProcesso(itens[0], 0), Itens: itens)
                : (Linha: DeGrupo(grupo.Key, itens, expandidos.Contains(grupo.Key)), Itens: itens);
        }).ToDictionary(g => g.Linha.Chave);

        var linhas = new List<Linha>();
        foreach (var linha in Ordenar(grupos.Values.Select(g => g.Linha), opcoes))
        {
            linhas.Add(linha);
            if (linha.EhGrupo && linha.Expandido)
            {
                linhas.AddRange(Ordenar(grupos[linha.Chave].Itens.Select(p => DeProcesso(p, 1)), opcoes));
            }
        }

        return linhas;
    }

    private static Linha DeProcesso(Processo p, int nivel) => new()
    {
        Chave = string.Create(CultureInfo.InvariantCulture, $"pid:{p.Pid}:{p.CriadoEm?.UtcTicks ?? 0}"),
        Nome = p.Nome,
        Nivel = nivel,
        Processo = p,
        Cpu = p.Cpu,
        Memoria = p.ConjuntoPrivado,
        Confirmada = p.Confirmada,
        Es = p.EsPorSegundo,
        Disco = p.DiscoPorSegundo,
        Rede = p.RedePorSegundo,
        Gpu = p.Gpu,
    };

    private static Linha DeGrupo(string chave, List<Processo> itens, bool expandido)
    {
        var principal = itens.OrderBy(p => p.CriadoEm ?? DateTimeOffset.MaxValue).ThenBy(p => p.Pid).First();
        return new Linha
        {
            Chave = chave,
            Nome = principal.NomeDoGrupo,
            EhGrupo = true,
            Expandido = expandido,
            Quantidade = itens.Count,
            Processo = principal,
            Cpu = Somar(itens.Select(p => p.Cpu)),
            Memoria = (long?)Somar(itens.Select(p => (double?)p.ConjuntoPrivado)),
            Confirmada = (long?)Somar(itens.Select(p => (double?)p.Confirmada)),
            Es = Somar(itens.Select(p => p.EsPorSegundo)),
            Disco = Somar(itens.Select(p => p.DiscoPorSegundo)),
            Rede = Somar(itens.Select(p => p.RedePorSegundo)),
            Gpu = Somar(itens.Select(p => p.Gpu)) is { } gpu ? Math.Min(gpu, 100) : null,
        };
    }

    /// <summary>Soma o que foi medido; nulo quando nada foi medido.</summary>
    public static double? Somar(IEnumerable<double?> valores)
    {
        double? soma = null;
        foreach (var valor in valores)
        {
            if (valor is not null)
            {
                soma = (soma ?? 0) + valor;
            }
        }

        return soma;
    }

    private static bool Passa(Processo p, Filtro filtro) => filtro switch
    {
        Filtro.ComJanela => p.TemJanela,
        Filtro.DoWindows => p.DoWindows,
        Filtro.ForaDoWindows => !p.DoWindows && p.Caminho is not null,
        Filtro.SemAssinaturaValida => p.Assinatura.Estado is EstadoAssinatura.SemAssinatura or EstadoAssinatura.Invalida,
        Filtro.ComServicos => p.Servicos.Count > 0,
        Filtro.ConsumindoAgora => p.Cpu >= 1 || p.EsPorSegundo >= 1_048_576 || p.Gpu >= 1
            || p.DiscoPorSegundo >= 1_048_576 || p.RedePorSegundo >= 125_000,
        _ => true,
    };

    private static bool Contem(Processo p, string pesquisa)
    {
        var termo = pesquisa.Trim();
        if (termo.Length == 0)
        {
            return true;
        }

        bool Tem(string? texto) => texto is not null
            && Comparador.IndexOf(texto, termo, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        return Tem(p.Nome) || Tem(p.NomeDoGrupo) || Tem(p.Descricao) || Tem(p.Fabricante) || Tem(p.Caminho)
            || Tem(p.Pid.ToString(CultureInfo.InvariantCulture)) || p.Servicos.Any(Tem);
    }

    /// <summary>Valores não medidos ficam sempre no fim, em qualquer direção.</summary>
    private static List<Linha> Ordenar(IEnumerable<Linha> linhas, Opcoes opcoes)
    {
        IComparable? Valor(Linha l) => opcoes.Ordem switch
        {
            Coluna.Nome => null,
            Coluna.Pid => l.Processo.Pid,
            Coluna.Cpu => l.Cpu,
            Coluna.Memoria => l.Memoria,
            Coluna.Confirmada => l.Confirmada,
            Coluna.Es => l.Es,
            Coluna.Disco => l.Disco,
            Coluna.Rede => l.Rede,
            Coluna.Gpu => l.Gpu,
            _ => null,
        };

        string? Texto(Linha l) => opcoes.Ordem switch
        {
            Coluna.Nome => l.Nome,
            Coluna.Fabricante => l.Processo.Fabricante,
            Coluna.Assinatura => l.Processo.Assinatura.Texto,
            _ => null,
        };

        var porTexto = opcoes.Ordem is Coluna.Nome or Coluna.Fabricante or Coluna.Assinatura;
        var lista = linhas.ToList();
        lista.Sort((a, b) =>
        {
            int resultado;
            if (porTexto)
            {
                var (x, y) = (Texto(a), Texto(b));
                if (x is null || y is null)
                {
                    resultado = x is null ? (y is null ? 0 : 1) : -1;
                }
                else
                {
                    resultado = Comparador.Compare(x, y, CompareOptions.IgnoreCase) * (opcoes.Descendente ? -1 : 1);
                }
            }
            else
            {
                var (x, y) = (Valor(a), Valor(b));
                if (x is null || y is null)
                {
                    resultado = x is null ? (y is null ? 0 : 1) : -1;
                }
                else
                {
                    resultado = x.CompareTo(y) * (opcoes.Descendente ? -1 : 1);
                }
            }

            // Desempate estável, para as linhas não trocarem de lugar a cada atualização.
            return resultado != 0 ? resultado : string.CompareOrdinal(a.Chave, b.Chave);
        });
        return lista;
    }
}
