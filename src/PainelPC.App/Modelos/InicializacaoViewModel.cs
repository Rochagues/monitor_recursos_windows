using System.ComponentModel;
using System.Reflection;
using System.Windows.Data;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;
using PainelPC.Windows.Coleta;

namespace PainelPC.App.Modelos;

public sealed class InicializacaoViewModel : PaginaViewModel
{
    private static readonly System.Globalization.CompareInfo Comparador =
        System.Globalization.CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    private readonly ILogger _log;
    private string _pesquisa = "";
    private string _estado = "";
    private bool _carregado;

    public InicializacaoViewModel(Secao secao, ILogger log)
        : base(secao)
    {
        _log = log;
        Atualizar = new AsyncRelayCommand(CarregarAsync);
    }

    public ICommand Atualizar { get; }

    public ICollectionView? Programas { get; private set; }

    public ICollectionView? Servicos { get; private set; }

    public ICollectionView? Tarefas { get; private set; }

    public string Estado
    {
        get => _estado;
        private set => SetProperty(ref _estado, value);
    }

    public string Pesquisa
    {
        get => _pesquisa;
        set
        {
            if (SetProperty(ref _pesquisa, value))
            {
                Programas?.Refresh();
                Servicos?.Refresh();
                Tarefas?.Refresh();
            }
        }
    }

    public override void Abrir()
    {
        if (!_carregado)
        {
            _carregado = true;
            Atualizar.Execute(null);
        }
    }

    private async Task CarregarAsync()
    {
        Estado = "Lendo…";
        var falhas = new List<string>();

        async Task<List<T>> Ler<T>(string nome, Func<IReadOnlyList<T>> leitura)
        {
            try
            {
                return await Task.Run(() => leitura().ToList());
            }
            catch (Exception e)
            {
                _log.LogError(e, "Falha ao ler {Lista}", nome);
                falhas.Add($"{nome}: {Formatos.NaoDisponivel} ({e.Message})");
                return [];
            }
        }

        var programas = await Ler("Inicialização", ColetorDeInicializacao.Listar);
        var servicos = await Ler("Serviços", ColetorDeServicos.Listar);
        var tarefas = await Ler("Tarefas", ColetorDeTarefas.Listar);
        Programas = Vista(programas);
        Servicos = Vista(servicos);
        Tarefas = Vista(tarefas);
        OnPropertyChanged(nameof(Programas));
        OnPropertyChanged(nameof(Servicos));
        OnPropertyChanged(nameof(Tarefas));

        _log.LogInformation(
            "Listas lidas: {Programas} programas, {Servicos} serviços, {Tarefas} tarefas",
            programas.Count, servicos.Count, tarefas.Count);
        Estado = $"{programas.Count} programas de inicialização, {servicos.Count} serviços, {tarefas.Count} tarefas. "
            + "Sem administrador, tarefas de outras contas podem não aparecer. "
            + string.Join(" ", falhas);
    }

    private ListCollectionView Vista<T>(List<T> itens)
    {
        var propriedades = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return new ListCollectionView(itens)
        {
            Filter = item => _pesquisa.Trim().Length == 0 || propriedades.Any(p =>
                p.GetValue(item)?.ToString() is { } texto && Comparador.IndexOf(
                    texto, _pesquisa.Trim(),
                    System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0),
        };
    }
}
