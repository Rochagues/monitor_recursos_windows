using System.Runtime.InteropServices;
using PainelPC.Core.Monitoramento;

namespace PainelPC.Windows.Coleta;

/// <summary>Tarefas agendadas visíveis para o usuário atual. Sem administrador a lista pode ser parcial.</summary>
public static class ColetorDeTarefas
{
    public static IReadOnlyList<TarefaAgendada> Listar()
    {
        var tipo = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("O Agendador de Tarefas não está disponível.");
        dynamic servico = Activator.CreateInstance(tipo)!;
        servico.Connect();
        var lista = new List<TarefaAgendada>();
        Percorrer(servico.GetFolder("\\"), lista);
        return lista;
    }

    private static void Percorrer(dynamic pasta, List<TarefaAgendada> lista)
    {
        try
        {
            foreach (dynamic tarefa in pasta.GetTasks(1)) // 1 = incluir ocultas
            {
                try
                {
                    lista.Add(Ler(tarefa, (string)pasta.Path));
                }
                catch (Exception e) when (e is COMException or UnauthorizedAccessException or FileNotFoundException)
                {
                    // Tarefa sem permissão de leitura: fica de fora.
                }
            }

            foreach (dynamic filha in pasta.GetFolders(0))
            {
                Percorrer(filha, lista);
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or FileNotFoundException)
        {
            // Pasta sem permissão de leitura.
        }
    }

    private static TarefaAgendada Ler(dynamic tarefa, string pasta)
    {
        dynamic definicao = tarefa.Definition;
        var gatilhos = new List<string>();
        foreach (dynamic gatilho in definicao.Triggers)
        {
            gatilhos.Add((int)gatilho.Type switch
            {
                0 => "Evento",
                1 => "Uma vez",
                2 => "Diário",
                3 => "Semanal",
                4 or 5 => "Mensal",
                6 => "Quando ocioso",
                7 => "Ao registrar",
                8 => "Na inicialização do Windows",
                9 => "Ao entrar na conta",
                11 => "Mudança de sessão",
                _ => "Outro",
            });
        }

        var acoes = new List<string>();
        foreach (dynamic acao in definicao.Actions)
        {
            acoes.Add((int)acao.Type == 0
                ? $"{(string)acao.Path} {(string?)acao.Arguments}".Trim()
                : "Componente interno do Windows");
        }

        return new TarefaAgendada(
            (string)tarefa.Name,
            pasta,
            (int)tarefa.State switch
            {
                1 => "Desabilitada",
                2 => "Na fila",
                3 => "Pronta",
                4 => "Em execução",
                _ => Formatos.NaoDisponivel,
            },
            string.Join(", ", gatilhos.Distinct()),
            string.Join("; ", acoes),
            (string?)definicao.Principal.UserId ?? (string?)definicao.Principal.GroupId,
            (string?)definicao.RegistrationInfo.Author,
            (string?)definicao.RegistrationInfo.Description,
            Data((DateTime)tarefa.LastRunTime),
            Data((DateTime)tarefa.NextRunTime));
    }

    /// <summary>O agendador usa datas em 1899 para "nunca".</summary>
    private static DateTime? Data(DateTime valor) => valor.Year < 2000 ? null : valor;
}
