using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PainelPC.Core;
using PainelPC.Core.Logs;
using PainelPC.Data;

namespace PainelPC.App;

public partial class App : Application
{
    /// <summary>Abre a janela, passa por todas as telas e encerra. Usado na integração contínua.</summary>
    private const string ArgumentoDeTeste = "--teste-de-abertura";

    private ILoggerFactory? _logs;
    private ILogger? _log;
    private bool _emTeste;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _emTeste = e.Args.Contains(ArgumentoDeTeste);
        DispatcherUnhandledException += AoFalhar;

        try
        {
            var caminhos = CaminhosDoApp.DoUsuarioAtual();
            _logs = LoggerFactory.Create(construtor =>
                construtor.AddProvider(new ProvedorDeLogEmArquivo(caminhos.PastaDeLogs)));
            _log = _logs.CreateLogger("PainelPC");
            _log.LogInformation("Iniciando o PainelPC {Versao}", typeof(App).Assembly.GetName().Version);

            var banco = new BancoDeDados(caminhos.ArquivoDoBanco);
            banco.Inicializar();
            var versao = banco.LerVersao();
            _log.LogInformation("Banco pronto na versão {Versao}", versao);

            var modelo = new JanelaPrincipalViewModel(caminhos, versao);
            var janela = new JanelaPrincipal { DataContext = modelo };
            MainWindow = janela;
            if (_emTeste)
            {
                janela.ContentRendered += (_, _) => PercorrerTelas(janela, modelo);
            }

            janela.Show();
        }
        catch (Exception erro)
        {
            Encerrar(erro, "Não foi possível iniciar o PainelPC.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.LogInformation("Encerrando (código {Codigo})", e.ApplicationExitCode);
        _logs?.Dispose();
        base.OnExit(e);
    }

    private void PercorrerTelas(Window janela, JanelaPrincipalViewModel modelo)
    {
        foreach (var pagina in modelo.Paginas)
        {
            modelo.Selecionada = pagina;
            janela.UpdateLayout();
            _log?.LogInformation("Tela aberta: {Tela}", pagina.Titulo);
        }

        Shutdown(0);
    }

    private void AoFalhar(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Encerrar(e.Exception, "O PainelPC encontrou um erro e será fechado.");
    }

    private void Encerrar(Exception erro, string mensagem)
    {
        _log?.LogCritical(erro, "{Mensagem}", mensagem);
        if (!_emTeste)
        {
            MessageBox.Show(
                $"{mensagem}\n\n{erro.Message}", "PainelPC", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        Shutdown(1);
    }
}
