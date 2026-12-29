namespace PainelPC.Core.Navegacao;

/// <summary>Uma tela do aplicativo, conforme a seção 3 do plano.</summary>
public sealed record Secao(string Id, string Titulo, string Descricao, string FasePrevista);

public static class CatalogoDeSecoes
{
    public const string Configuracoes = "configuracoes";

    public static IReadOnlyList<Secao> Todas { get; } =
    [
        new("visao-geral", "Visão geral",
            "Nota geral, totais da máquina, maiores consumidores e alertas.", "(a) e (c)"),
        new("processos", "Processos",
            "Processos agrupados por aplicativo, com detalhes e recomendação.", "(a) e (b)"),
        new("inicializacao", "Inicialização, serviços e tarefas",
            "Programas de inicialização, serviços e tarefas agendadas.", "(a) e (b)"),
        new("historico", "Histórico",
            "Consumo constante, picos e possíveis vazamentos de memória.", "(a)"),
        new("notas", "Notas",
            "Notas de desempenho com fórmula, métricas, causas e melhorias.", "(c)"),
        new("otimizacoes", "Otimizações",
            "Propostas, simulação e aprovação item a item.", "(d)"),
        new("alteracoes", "Alterações",
            "Registro do que foi alterado, com \"Desfazer\" e antes/depois.", "(d)"),
        new("conhecimento", "Conhecimento e ignorados",
            "Regras do usuário e a lista \"sempre ignorar\".", "(b)"),
        new(Configuracoes, "Configurações",
            "Coleta, retenção, métricas detalhadas e início com o Windows.", "(a)"),
    ];
}
