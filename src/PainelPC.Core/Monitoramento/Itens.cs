namespace PainelPC.Core.Monitoramento;

public sealed record Servico(
    string Nome,
    string Exibicao,
    string Estado,
    string TipoDeInicio,
    int? Pid,
    string? Conta,
    string? Caminho,
    string? Dependencias,
    string? Descricao);

public sealed record ItemDeInicializacao(
    string Nome,
    string Origem,
    string Local,
    string? Comando,
    string Estado,
    string? Fabricante);

public sealed record TarefaAgendada(
    string Nome,
    string Pasta,
    string Estado,
    string Gatilhos,
    string? Acao,
    string? Conta,
    string? Autor,
    string? Descricao,
    DateTime? UltimaExecucao,
    DateTime? ProximaExecucao);
