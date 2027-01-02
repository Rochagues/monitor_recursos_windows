using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using PainelPC.Core;
using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;

namespace PainelPC.App.Modelos;

public sealed class JanelaPrincipalViewModel : ObservableObject
{
    private readonly ServicoDeMonitoramento _servico;
    private readonly VisaoGeralViewModel _visaoGeral;
    private PaginaViewModel _selecionada;
    private Fotografia? _ultima;
    private string _consumoProprio = "Consumo do PainelPC: coletando…";
    private bool _minimizado;

    public JanelaPrincipalViewModel(
        ServicoDeMonitoramento servico, CaminhosDoApp caminhos, int versaoDoBanco, ILogger log, Dispatcher interface_)
    {
        _servico = servico;
        var metricas = Metricas = new MetricasDetalhadasViewModel(servico, log);
        var secoes = CatalogoDeSecoes.Todas.ToDictionary(s => s.Id);
        _visaoGeral = new VisaoGeralViewModel(secoes["visao-geral"]);
        Paginas = CatalogoDeSecoes.Todas.Select(secao => secao.Id switch
        {
            "visao-geral" => _visaoGeral,
            "processos" => new ProcessosViewModel(secao, metricas),
            "inicializacao" => new InicializacaoViewModel(secao, log),
            "historico" => new HistoricoViewModel(secao, servico.Historico, log),
            CatalogoDeSecoes.Configuracoes => new ConfiguracoesViewModel(
                secao,
                [
                    new("Pasta de dados", caminhos.PastaDeDados),
                    new("Banco de dados", caminhos.ArquivoDoBanco),
                    new("Versão do banco", versaoDoBanco.ToString(CultureInfo.CurrentCulture)),
                    new("Pasta de logs", caminhos.PastaDeLogs),
                    new("Intervalo de coleta", "2 s com a janela aberta, 10 s minimizada"),
                    new("Retenção do histórico", "10 s por 24 h, 1 min por 30 dias, 1 h por 1 ano; teto de 500 MB"),
                ],
                metricas),
            _ => new PaginaViewModel(secao),
        }).ToList();
        _selecionada = _visaoGeral;

        servico.Amostrado += foto => interface_.BeginInvoke(() => Receber(foto));
    }

    public IReadOnlyList<PaginaViewModel> Paginas { get; }

    public MetricasDetalhadasViewModel Metricas { get; }

    /// <summary>Abre a tela pelo identificador do catálogo, se existir.</summary>
    public void Abrir(string id)
    {
        var indice = CatalogoDeSecoes.Todas.ToList().FindIndex(s => s.Id == id);
        if (indice >= 0)
        {
            Selecionada = Paginas[indice];
        }
    }

    public PaginaViewModel Selecionada
    {
        get => _selecionada;
        set
        {
            // A lista pode informar "nada selecionado"; a tela atual é mantida.
            if (value is not null && SetProperty(ref _selecionada, value))
            {
                if (_ultima is not null)
                {
                    value.Receber(_ultima);
                }

                value.Abrir();
            }
        }
    }

    public string ConsumoProprio
    {
        get => _consumoProprio;
        private set => SetProperty(ref _consumoProprio, value);
    }

    public bool Minimizado
    {
        set
        {
            _minimizado = value;
            _servico.Minimizado = value;
        }
    }

    private void Receber(Fotografia foto)
    {
        _ultima = foto;
        _visaoGeral.Registrar(foto);
        var proprios = foto.Processos
            .Where(p => p.Pid == Environment.ProcessId || p.Pid == _servico.PidDoColetor).ToList();
        ConsumoProprio = "Consumo do PainelPC: CPU "
            + Formatos.Percentual(MontadorDeLinhas.Somar(proprios.Select(p => p.Cpu)))
            + " · memória "
            + Formatos.Memoria((long?)MontadorDeLinhas.Somar(proprios.Select(p => (double?)p.ConjuntoPrivado)));

        // Minimizado, a interface não precisa ser redesenhada.
        if (!_minimizado)
        {
            Selecionada.Receber(foto);
        }
    }
}
