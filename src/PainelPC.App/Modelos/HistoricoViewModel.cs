using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PainelPC.Core.Historico;
using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;
using PainelPC.Data;

namespace PainelPC.App.Modelos;

public sealed record Periodo(string Texto, TimeSpan Duracao);

/// <summary>Uma linha do histórico. As propriedades numéricas permitem ordenar as colunas.</summary>
public sealed class AppNoHistoricoViewModel(AplicativoNoHistorico app)
{
    public AplicativoNoHistorico App { get; } = app;
    public string Nome => App.Nome;
    public double? CpuMedia => App.Resumo.CpuMedia;
    public double? CpuMaxima => App.Resumo.CpuMaxima;
    public double? MemoriaMedia => App.Resumo.MemoriaMedia;
    public double? MemoriaMaxima => App.Resumo.MemoriaMaxima;
    public double Presenca => 100 * App.Resumo.Presenca;
    public int Picos => App.Resumo.Picos;
    public string CpuMediaTexto => Formatos.Percentual(CpuMedia);
    public string CpuMaximaTexto => Formatos.Percentual(CpuMaxima);
    public string MemoriaMediaTexto => Formatos.Memoria((long?)MemoriaMedia);
    public string MemoriaMaximaTexto => Formatos.Memoria((long?)MemoriaMaxima);
    public string PresencaTexto => Formatos.Percentual(Presenca);

    public string Observacoes
    {
        get
        {
            var textos = new List<string>();
            if (App.Resumo.ConsumoConstante)
            {
                textos.Add("Consumo constante de CPU");
            }

            if (App.Resumo.PossivelVazamento is { } v)
            {
                textos.Add(string.Create(CultureInfo.GetCultureInfo("pt-BR"),
                    $"Possível vazamento: +{v.MbPorHora:N0} MB/h por {v.Duracao.TotalHours:N1} h (R² {v.R2:N2})"));
            }

            return string.Join(". ", textos);
        }
    }
}

public sealed class HistoricoViewModel : PaginaViewModel
{
    private readonly HistoricoRepositorio _historico;
    private readonly ILogger _log;
    private List<AppNoHistoricoViewModel> _todos = [];
    private string _pesquisa = "";
    private Periodo _periodo;
    private AppNoHistoricoViewModel? _selecionado;
    private string _estado = "";

    public HistoricoViewModel(Secao secao, HistoricoRepositorio historico, ILogger log)
        : base(secao)
    {
        _historico = historico;
        _log = log;
        _periodo = Periodos[0];
        Atualizar = new AsyncRelayCommand(CarregarAsync);
    }

    public ICommand Atualizar { get; }

    public IReadOnlyList<Periodo> Periodos { get; } =
    [
        new("Última hora", TimeSpan.FromHours(1)),
        new("Últimas 24 horas", TimeSpan.FromHours(24)),
        new("Últimos 7 dias", TimeSpan.FromDays(7)),
        new("Últimos 30 dias", TimeSpan.FromDays(30)),
    ];

    public string Criterios { get; } = string.Create(CultureInfo.GetCultureInfo("pt-BR"),
        $"Consumo constante: CPU média ≥ {Analise.CpuConstante:N0}% em pelo menos {Analise.FracaoConstante:P0} do tempo coletado. ")
        + string.Create(CultureInfo.GetCultureInfo("pt-BR"),
        $"Pico: CPU ≥ {Analise.CpuDePico:N0}%. Possível vazamento: memória confirmada subindo ≥ {Analise.MbPorHoraMinimo:N0} MB/h ")
        + string.Create(CultureInfo.GetCultureInfo("pt-BR"),
        $"por {Analise.DuracaoMinima.TotalHours:N0} h ou mais (R² ≥ {Analise.R2Minimo:N1}). É um indício, não uma prova.");

    public Periodo Periodo
    {
        get => _periodo;
        set
        {
            if (SetProperty(ref _periodo, value))
            {
                Atualizar.Execute(null);
            }
        }
    }

    public string Pesquisa
    {
        get => _pesquisa;
        set
        {
            if (SetProperty(ref _pesquisa, value))
            {
                OnPropertyChanged(nameof(Aplicativos));
            }
        }
    }

    public IReadOnlyList<AppNoHistoricoViewModel> Aplicativos => _todos
        .Where(a => CultureInfo.GetCultureInfo("pt-BR").CompareInfo.IndexOf(
            a.Nome, _pesquisa.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
        .ToList();

    public AppNoHistoricoViewModel? Selecionado
    {
        get => _selecionado;
        set
        {
            if (SetProperty(ref _selecionado, value))
            {
                OnPropertyChanged(nameof(CpuDoApp));
                OnPropertyChanged(nameof(MemoriaDoApp));
            }
        }
    }

    public IReadOnlyList<PontoDoGrafico> CpuDoApp =>
        _selecionado?.App.Pontos.Select(p => new PontoDoGrafico(p.Instante, p.CpuMedia)).ToList() ?? [];

    public IReadOnlyList<PontoDoGrafico> MemoriaDoApp =>
        _selecionado?.App.Pontos.Select(p => new PontoDoGrafico(p.Instante, p.MemoriaMedia / 1048576)).ToList() ?? [];

    public IReadOnlyList<PontoDoGrafico> CpuDaMaquina { get; private set; } = [];

    public IReadOnlyList<PontoDoGrafico> MemoriaDaMaquina { get; private set; } = [];

    public string Estado
    {
        get => _estado;
        private set => SetProperty(ref _estado, value);
    }

    public override void Abrir() => Atualizar.Execute(null);

    private async Task CarregarAsync()
    {
        try
        {
            Estado = "Consultando…";
            var agora = DateTimeOffset.Now;
            var desde = agora - _periodo.Duracao;
            var (apps, sistema) = await Task.Run(() => (_historico.Aplicativos(desde, agora), _historico.Sistema(desde)));

            var nome = _selecionado?.App.Chave;
            _todos = apps.Select(a => new AppNoHistoricoViewModel(a))
                .OrderByDescending(a => a.CpuMedia).ThenByDescending(a => a.MemoriaMedia).ToList();
            CpuDaMaquina = sistema.Select(p => new PontoDoGrafico(p.Instante, p.Cpu)).ToList();
            MemoriaDaMaquina = sistema.Select(p => new PontoDoGrafico(p.Instante, p.RamUsada / 1073741824)).ToList();
            OnPropertyChanged(nameof(Aplicativos));
            OnPropertyChanged(nameof(CpuDaMaquina));
            OnPropertyChanged(nameof(MemoriaDaMaquina));
            Selecionado = _todos.FirstOrDefault(a => a.App.Chave == nome) ?? _todos.FirstOrDefault();
            Estado = _todos.Count == 0
                ? "Ainda não há dados neste período. O histórico é gravado enquanto o PainelPC está aberto; "
                    + "os primeiros dados aparecem após cerca de 2 minutos."
                : $"{_todos.Count} aplicativos. {sistema.Count} minutos coletados no período.";
        }
        catch (Exception e)
        {
            _log.LogError(e, "Falha ao consultar o histórico");
            Estado = "Histórico não disponível: " + e.Message;
        }
    }
}
