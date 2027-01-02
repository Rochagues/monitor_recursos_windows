namespace PainelPC.Core.Monitoramento;

/// <summary>
/// Descrições em linguagem simples de componentes do Windows. Só valem quando o arquivo está no
/// local esperado e tem assinatura válida da Microsoft: o nome sozinho nunca basta.
/// A base completa e editável é da fase (b).
/// </summary>
public static class DescricoesDoWindows
{
    private static readonly Dictionary<string, string> Textos = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"explorer.exe"] = "Área de trabalho, barra de tarefas e janelas de arquivos.",
        [@"System32\ntoskrnl.exe"] = "Núcleo do Windows.",
        [@"System32\smss.exe"] = "Cria as sessões de usuário do Windows.",
        [@"System32\csrss.exe"] = "Parte essencial do subsistema do Windows.",
        [@"System32\wininit.exe"] = "Inicia os serviços básicos do Windows.",
        [@"System32\winlogon.exe"] = "Cuida da entrada e saída do usuário.",
        [@"System32\services.exe"] = "Inicia e controla os serviços do Windows.",
        [@"System32\lsass.exe"] = "Cuida de senhas e autenticação.",
        [@"System32\svchost.exe"] = "Hospeda um ou mais serviços do Windows (veja a lista de serviços).",
        [@"System32\dwm.exe"] = "Desenha as janelas e os efeitos visuais na tela.",
        [@"System32\fontdrvhost.exe"] = "Processa as fontes de texto de forma isolada.",
        [@"System32\sihost.exe"] = "Apoia o menu Iniciar, a barra de tarefas e as notificações.",
        [@"System32\taskhostw.exe"] = "Executa tarefas do Windows baseadas em bibliotecas.",
        [@"System32\RuntimeBroker.exe"] = "Controla as permissões de aplicativos da Microsoft Store.",
        [@"System32\ctfmon.exe"] = "Cuida do teclado, dos idiomas e da entrada de texto.",
        [@"System32\conhost.exe"] = "Janela usada por programas de linha de comando.",
        [@"System32\dllhost.exe"] = "Executa componentes a pedido de outros programas.",
        [@"System32\spoolsv.exe"] = "Controla a fila de impressão.",
        [@"System32\SearchIndexer.exe"] = "Indexa arquivos para a pesquisa do Windows.",
        [@"System32\SecurityHealthService.exe"] = "Acompanha o estado da Segurança do Windows.",
        [@"System32\SecurityHealthSystray.exe"] = "Ícone da Segurança do Windows na barra de tarefas.",
        [@"System32\audiodg.exe"] = "Processa o áudio do computador.",
        [@"System32\WUDFHost.exe"] = "Executa drivers de dispositivos de forma isolada.",
        [@"System32\wbem\WmiPrvSE.exe"] = "Fornece informações do sistema a outros programas.",
        [@"System32\ApplicationFrameHost.exe"] = "Desenha a moldura de aplicativos da Microsoft Store.",
        [@"System32\smartscreen.exe"] = "Confere a reputação de arquivos e programas baixados.",
        [@"System32\Taskmgr.exe"] = "Gerenciador de Tarefas.",
        [@"System32\LogonUI.exe"] = "Mostra a tela de entrada.",
        [@"System32\MoUsoCoreWorker.exe"] = "Coordena o Windows Update.",
        [@"System32\notepad.exe"] = "Bloco de Notas.",
        [@"SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe"] = "Janela de pesquisa do Windows.",
        [@"SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe"] = "Menu Iniciar.",
        [@"SystemApps\ShellExperienceHost_cw5n1h2txyewy\ShellExperienceHost.exe"] = "Elementos da interface, como notificações e relógio.",
    };

    public static string? Obter(string? caminho, string pastaDoWindows, Assinatura assinatura)
    {
        if (!Agrupamento.EstaNaPasta(caminho, pastaDoWindows)
            || assinatura.Estado != EstadoAssinatura.Valida
            || assinatura.Assinante?.StartsWith("Microsoft ", StringComparison.Ordinal) != true)
        {
            return null;
        }

        return Textos.GetValueOrDefault(caminho![(pastaDoWindows.TrimEnd('\\').Length + 1)..]);
    }
}
