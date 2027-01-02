using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;

namespace PainelPC.App.Modelos;

public sealed record Detalhe(string Rotulo, string Valor);

/// <summary>Base das telas. Sem conteúdo próprio, mostra em que fase a tela será feita.</summary>
public class PaginaViewModel(Secao secao) : ObservableObject
{
    public string Titulo { get; } = secao.Titulo;

    public string Descricao { get; } = secao.Descricao;

    public string Situacao { get; } = $"Ainda não implementado. Previsto para a fase {secao.FasePrevista}.";

    /// <summary>Chamado ao abrir a tela.</summary>
    public virtual void Abrir()
    {
    }

    /// <summary>Chamado a cada amostra, somente na tela visível.</summary>
    public virtual void Receber(Fotografia foto)
    {
    }
}

/// <summary>Botão que liga a coleta elevada de disco e rede por processo.</summary>
public sealed class MetricasDetalhadasViewModel : ObservableObject
{
    private readonly ServicoDeMonitoramento _servico;
    private string _estado = "Disco e rede por processo exigem administrador.";
    private bool _ativando;

    public MetricasDetalhadasViewModel(ServicoDeMonitoramento servico, ILogger log)
    {
        _servico = servico;
        Ativar = new AsyncRelayCommand(
            async () =>
            {
                _ativando = true;
                try
                {
                    Estado = "Aguardando a confirmação do Windows…";
                    await _servico.AtivarColetaDetalhadaAsync();
                    Estado = "Métricas detalhadas ativas.";
                }
                catch (OperationCanceledException e)
                {
                    Estado = e.Message;
                }
                catch (Exception e)
                {
                    log.LogError(e, "Falha ao ativar as métricas detalhadas");
                    Estado = "Não foi possível ativar: " + e.Message;
                }
                finally
                {
                    _ativando = false;
                }
            },
            () => !_ativando && !_servico.ColetaDetalhadaAtiva);
    }

    public ICommand Ativar { get; }

    public string Estado
    {
        get => _estado;
        private set => SetProperty(ref _estado, value);
    }

    public void Atualizar()
    {
        if (!_ativando && !_servico.ColetaDetalhadaAtiva && _servico.ErroDaColetaDetalhada is { } erro)
        {
            Estado = "A coleta detalhada parou: " + erro;
        }

        ((IRelayCommand)Ativar).NotifyCanExecuteChanged();
    }
}

public sealed class ConfiguracoesViewModel(
    Secao secao, IReadOnlyList<Detalhe> detalhes, MetricasDetalhadasViewModel metricas) : PaginaViewModel(secao)
{
    public IReadOnlyList<Detalhe> Detalhes { get; } = detalhes;

    public MetricasDetalhadasViewModel Metricas { get; } = metricas;
}
