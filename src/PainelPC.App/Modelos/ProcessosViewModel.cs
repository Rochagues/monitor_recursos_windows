using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PainelPC.Core.Monitoramento;
using PainelPC.Core.Navegacao;

namespace PainelPC.App.Modelos;

public sealed record OpcaoDeFiltro(Filtro Valor, string Texto);

public sealed class LinhaViewModel : ObservableObject
{
    private Linha _linha;

    public LinhaViewModel(Linha linha) => _linha = linha;

    public Linha Linha => _linha;

    public string Chave => _linha.Chave;
    public string Nome => _linha.EhGrupo ? $"{_linha.Nome} ({_linha.Quantidade})" : _linha.Nome;
    public bool EhGrupo => _linha.EhGrupo;
    public string Seta => _linha.Expandido ? "▾" : "▸";
    public System.Windows.Thickness Recuo => new(_linha.Nivel * 20, 0, 0, 0);
    public string Pid => _linha.EhGrupo ? "" : _linha.Processo.Pid.ToString(CultureInfo.InvariantCulture);
    public string Cpu => Formatos.Percentual(_linha.Cpu);
    public string Memoria => Formatos.Memoria(_linha.Memoria);
    public string Confirmada => Formatos.Memoria(_linha.Confirmada);
    public string Es => Formatos.Disco(_linha.Es);
    public string Disco => Formatos.Disco(_linha.Disco);
    public string Rede => Formatos.Rede(_linha.Rede);
    public string Gpu => Formatos.Percentual(_linha.Gpu);
    public string Fabricante => _linha.Processo.Fabricante ?? Formatos.NaoDisponivel;
    public string Assinatura => _linha.Processo.Assinatura.Texto;

    public void Atualizar(Linha nova)
    {
        if (!ReferenceEquals(_linha, nova))
        {
            _linha = nova;
            OnPropertyChanged(string.Empty); // atualiza todas as colunas
        }
    }
}

public sealed class ProcessosViewModel : PaginaViewModel
{
    private readonly HashSet<string> _expandidos = new(StringComparer.Ordinal);
    private Opcoes _opcoes = new();
    private Fotografia? _foto;
    private LinhaViewModel? _selecionada;
    private IReadOnlyList<Detalhe> _detalhes = [];
    private string _resumo = "Coletando…";
    private bool _pausado;
    private bool _montando;

    public ProcessosViewModel(Secao secao, MetricasDetalhadasViewModel metricas)
        : base(secao) => Metricas = metricas;

    public MetricasDetalhadasViewModel Metricas { get; }

    public ObservableCollection<LinhaViewModel> Linhas { get; } = [];

    public IReadOnlyList<OpcaoDeFiltro> Filtros { get; } =
    [
        new(Filtro.Todos, "Todos"),
        new(Filtro.ComJanela, "Com janela aberta"),
        new(Filtro.ConsumindoAgora, "Consumindo agora"),
        new(Filtro.ForaDoWindows, "Fora da pasta do Windows"),
        new(Filtro.DoWindows, "Da pasta do Windows"),
        new(Filtro.ComServicos, "Com serviços"),
        new(Filtro.SemAssinaturaValida, "Sem assinatura válida"),
    ];

    public string Pesquisa
    {
        get => _opcoes.Pesquisa;
        set => Mudar(_opcoes with { Pesquisa = value });
    }

    public Filtro Filtro
    {
        get => _opcoes.Filtro;
        set => Mudar(_opcoes with { Filtro = value });
    }

    public bool Agrupar
    {
        get => _opcoes.Agrupar;
        set => Mudar(_opcoes with { Agrupar = value });
    }

    public Opcoes Opcoes => _opcoes;

    /// <summary>Congela a lista, para comparar valores com outra ferramenta.</summary>
    public bool Pausado
    {
        get => _pausado;
        set => SetProperty(ref _pausado, value);
    }

    public string Resumo
    {
        get => _resumo;
        private set => SetProperty(ref _resumo, value);
    }

    public LinhaViewModel? Selecionada
    {
        get => _selecionada;
        set
        {
            // Ao reordenar, a grade limpa a seleção; ela é restaurada em seguida.
            if (!_montando && SetProperty(ref _selecionada, value))
            {
                Detalhar();
            }
        }
    }

    public IReadOnlyList<Detalhe> Detalhes
    {
        get => _detalhes;
        private set => SetProperty(ref _detalhes, value);
    }

    public void Ordenar(Coluna coluna)
    {
        var textual = coluna is Coluna.Nome or Coluna.Fabricante or Coluna.Assinatura or Coluna.Pid;
        var descendente = _opcoes.Ordem == coluna ? !_opcoes.Descendente : !textual;
        Mudar(_opcoes with { Ordem = coluna, Descendente = descendente });
    }

    public void Expandir(LinhaViewModel linha, bool? expandir = null)
    {
        if (!linha.EhGrupo)
        {
            return;
        }

        var deveExpandir = expandir ?? !_expandidos.Contains(linha.Chave);
        if (deveExpandir ? _expandidos.Add(linha.Chave) : _expandidos.Remove(linha.Chave))
        {
            Montar();
        }
    }

    public override void Abrir() => Montar();

    public override void Receber(Fotografia foto)
    {
        Metricas.Atualizar();
        if (!_pausado)
        {
            _foto = foto;
            Montar();
        }
    }

    private void Mudar(Opcoes opcoes)
    {
        if (opcoes != _opcoes)
        {
            _opcoes = opcoes;
            OnPropertyChanged(string.Empty);
            Montar();
        }
    }

    private void Montar()
    {
        if (_foto is null)
        {
            return;
        }

        var linhas = MontadorDeLinhas.Montar(_foto.Processos, _opcoes, _expandidos);
        var chaveSelecionada = _selecionada?.Chave;
        _montando = true;
        try
        {
            // Altera a coleção no lugar, para manter a rolagem e a seleção.
            var existentes = Linhas.ToDictionary(l => l.Chave, StringComparer.Ordinal);
            for (var i = 0; i < linhas.Count; i++)
            {
                var chave = linhas[i].Chave;
                if (existentes.TryGetValue(chave, out var linha))
                {
                    if (!ReferenceEquals(Linhas[i], linha))
                    {
                        Linhas.Move(Linhas.IndexOf(linha), i);
                    }

                    linha.Atualizar(linhas[i]);
                }
                else
                {
                    Linhas.Insert(i, new LinhaViewModel(linhas[i]));
                }
            }

            while (Linhas.Count > linhas.Count)
            {
                Linhas.RemoveAt(Linhas.Count - 1);
            }
        }
        finally
        {
            _montando = false;
        }

        _selecionada = Linhas.FirstOrDefault(l => l.Chave == chaveSelecionada);
        OnPropertyChanged(nameof(Selecionada));
        Detalhar();
        Resumo = $"{_foto.Processos.Count} processos; {linhas.Count} linhas exibidas. "
            + $"Amostra das {_foto.Instante:HH:mm:ss}.";
    }

    private void Detalhar()
    {
        if (_selecionada is null)
        {
            Detalhes = [];
            return;
        }

        var linha = _selecionada.Linha;
        var p = linha.Processo;
        var detalhes = new List<Detalhe>
        {
            new("Nome", _selecionada.Nome),
            new("Descrição", p.Descricao is null ? Formatos.NaoDisponivel : $"{p.Descricao} ({p.OrigemDaDescricao})"),
            new("Fabricante", p.Fabricante ?? Formatos.NaoDisponivel),
            new("Caminho", p.Caminho ?? Formatos.NaoDisponivel),
            new("Assinatura digital", p.Assinatura.Texto
                + (p.Assinatura.PorCatalogo ? " (por catálogo)" : "")
                + (p.Assinatura.Estado == EstadoAssinatura.Valida ? ". Revogação não consultada (offline)." : "")),
            new(linha.EhGrupo ? "PID do processo mais antigo" : "PID", p.Pid.ToString(CultureInfo.InvariantCulture)),
            new("Processo pai", p.NomePai is null ? "encerrado ou " + Formatos.NaoDisponivel : $"{p.NomePai} (PID {p.PidPai})"),
            new("Iniciado em", p.CriadoEm?.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) ?? Formatos.NaoDisponivel),
        };
        var servicos = linha.EhGrupo
            ? _foto!.Processos.Where(x => x.ChaveDoGrupo == p.ChaveDoGrupo).SelectMany(x => x.Servicos).ToList()
            : p.Servicos;
        detalhes.Add(new("Serviços hospedados", servicos.Count == 0 ? "nenhum" : string.Join(Environment.NewLine, servicos)));

        // Só troca quando muda, para não perder o texto que o usuário selecionou para copiar.
        if (!detalhes.SequenceEqual(_detalhes))
        {
            Detalhes = detalhes;
        }
    }
}
