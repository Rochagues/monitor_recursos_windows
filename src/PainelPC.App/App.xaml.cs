using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PainelPC.App.Modelos;
using PainelPC.Core;
using PainelPC.Core.Logs;
using PainelPC.Data;

namespace PainelPC.App;

public partial class App : Application
{
    /// <summary>Passa por todas as telas e encerra. Aceita em seguida uma pasta para as capturas.</summary>
    private const string ArgumentoDeTeste = "--teste-de-abertura";

    private ILoggerFactory? _logs;
    private ILogger? _log;
    private ServicoDeMonitoramento? _servico;
    private bool _emTeste;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var posicaoDoTeste = Array.IndexOf(e.Args, ArgumentoDeTeste);
        _emTeste = posicaoDoTeste >= 0;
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

            _servico = new ServicoDeMonitoramento(banco, _log);
            var modelo = new JanelaPrincipalViewModel(_servico, caminhos, versao, _log, Dispatcher);
            var janela = new JanelaPrincipal { DataContext = modelo };
            MainWindow = janela;
            if (_emTeste)
            {
                ThemeMode = ThemeMode.Light;
                var teste = new TesteDeAbertura();
                var capturas = posicaoDoTeste + 1 < e.Args.Length ? e.Args[posicaoDoTeste + 1] : null;
                janela.ContentRendered += async (_, _) =>
                    Shutdown(await teste.ExecutarAsync(janela, modelo, _log, capturas));
            }

            janela.Show();
            _servico.Iniciar();
            AplicarArgumentos(e.Args, modelo);
        }
        catch (Exception erro)
        {
            Encerrar(erro, "Não foi possível iniciar o PainelPC.");
        }
    }

    /// <summary>"--tela processos" abre em uma tela; "--detalhado" já pede disco e rede. Usados na medição.</summary>
    private static void AplicarArgumentos(string[] argumentos, JanelaPrincipalViewModel modelo)
    {
        var posicao = Array.IndexOf(argumentos, "--tela");
        if (posicao >= 0 && posicao + 1 < argumentos.Length)
        {
            modelo.Abrir(argumentos[posicao + 1]);
        }

        if (argumentos.Contains("--detalhado"))
        {
            modelo.Metricas.Ativar.Execute(null);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Encerra o laço e o coletor elevado antes de fechar o log.
        if (_servico is { } servico)
        {
            Task.Run(async () => await servico.DisposeAsync()).Wait(TimeSpan.FromSeconds(10));
        }

        _log?.LogInformation("Encerrando (código {Codigo})", e.ApplicationExitCode);
        _logs?.Dispose();
        base.OnExit(e);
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
