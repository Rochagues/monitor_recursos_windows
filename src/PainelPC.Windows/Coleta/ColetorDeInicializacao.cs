using System.Diagnostics;
using Microsoft.Win32;
using PainelPC.Core.Monitoramento;

namespace PainelPC.Windows.Coleta;

/// <summary>
/// Chaves Run/RunOnce, pastas de inicialização e apps da Store. Somente leitura.
/// Não cobre extensões de shell, drivers e outros pontos de autoexecução.
/// </summary>
public static class ColetorDeInicializacao
{
    private const string Versao = @"Software\Microsoft\Windows\CurrentVersion";
    private const string Aprovados = Versao + @"\Explorer\StartupApproved";

    public static IReadOnlyList<ItemDeInicializacao> Listar()
    {
        var itens = new List<ItemDeInicializacao>();
        DoRegistro(itens, Registry.CurrentUser, "HKCU", Versao + @"\Run", "Run", "Usuário atual");
        DoRegistro(itens, Registry.CurrentUser, "HKCU", Versao + @"\RunOnce", null, "Usuário atual (uma vez)");
        DoRegistro(itens, Registry.LocalMachine, "HKLM", Versao + @"\Run", "Run", "Todos os usuários");
        DoRegistro(itens, Registry.LocalMachine, "HKLM", Versao + @"\RunOnce", null, "Todos os usuários (uma vez)");
        const string Versao32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion";
        DoRegistro(itens, Registry.LocalMachine, "HKLM", Versao32 + @"\Run", "Run32", "Todos os usuários (32 bits)");
        DoRegistro(itens, Registry.LocalMachine, "HKLM", Versao32 + @"\RunOnce", null, "Todos os usuários (32 bits, uma vez)");
        DaPasta(itens, Environment.SpecialFolder.Startup, Registry.CurrentUser, "Pasta de inicialização do usuário");
        DaPasta(itens, Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, "Pasta de inicialização comum");
        DaStore(itens);
        return itens;
    }

    private static void DoRegistro(
        List<ItemDeInicializacao> itens, RegistryKey raiz, string nomeDaRaiz, string caminho, string? aprovados, string origem)
    {
        using var chave = raiz.OpenSubKey(caminho);
        if (chave is null)
        {
            return;
        }

        using var estados = aprovados is null ? null : raiz.OpenSubKey($@"{Aprovados}\{aprovados}");
        foreach (var nome in chave.GetValueNames())
        {
            var comando = chave.GetValue(nome)?.ToString();
            if (nome.Length == 0 && string.IsNullOrEmpty(comando))
            {
                continue;
            }

            itens.Add(new ItemDeInicializacao(
                nome.Length == 0 ? "(padrão)" : nome, origem, $@"{nomeDaRaiz}\{caminho}", comando,
                Estado(estados, nome), Fabricante(Executavel(comando))));
        }
    }

    private static void DaPasta(
        List<ItemDeInicializacao> itens, Environment.SpecialFolder especial, RegistryKey raiz, string origem)
    {
        var pasta = Environment.GetFolderPath(especial);
        if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta))
        {
            return;
        }

        using var estados = raiz.OpenSubKey($@"{Aprovados}\StartupFolder");
        foreach (var arquivo in Directory.EnumerateFiles(pasta))
        {
            var nome = Path.GetFileName(arquivo);
            if (nome.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var alvo = nome.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? AlvoDoAtalho(arquivo) : arquivo;
            itens.Add(new ItemDeInicializacao(
                Path.GetFileNameWithoutExtension(arquivo), origem, pasta, alvo, Estado(estados, nome), Fabricante(alvo)));
        }
    }

    private static void DaStore(List<ItemDeInicializacao> itens)
    {
        const string Raiz = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
        using var apps = Registry.CurrentUser.OpenSubKey(Raiz);
        foreach (var pacote in apps?.GetSubKeyNames() ?? [])
        {
            using var chaveDoPacote = apps!.OpenSubKey(pacote);
            foreach (var tarefa in chaveDoPacote?.GetSubKeyNames() ?? [])
            {
                using var chave = chaveDoPacote!.OpenSubKey(tarefa);
                if (chave?.GetValue("State") is not int estado || chave.GetValue("LastDisabledTime") is null)
                {
                    continue;
                }

                itens.Add(new ItemDeInicializacao(
                    pacote.Split('_')[0], "App da Microsoft Store", $@"HKCU\{Raiz}\{pacote}\{tarefa}", tarefa,
                    estado is 2 or 4 ? "Habilitado" : "Desabilitado", null));
            }
        }
    }

    /// <summary>O Windows guarda a escolha do Gerenciador de Tarefas: primeiro byte ímpar = desabilitado.</summary>
    private static string Estado(RegistryKey? aprovados, string nome) =>
        aprovados?.GetValue(nome) is byte[] { Length: > 0 } dados && (dados[0] & 1) == 1 ? "Desabilitado" : "Habilitado";

    /// <summary>Extrai o executável de uma linha de comando, sem executar nada.</summary>
    public static string? Executavel(string? comando)
    {
        if (string.IsNullOrWhiteSpace(comando))
        {
            return null;
        }

        var texto = Environment.ExpandEnvironmentVariables(comando.Trim());
        if (texto[0] == '"')
        {
            var fim = texto.IndexOf('"', 1);
            return fim > 1 ? texto[1..fim] : null;
        }

        var exe = texto.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe >= 0 ? texto[..(exe + 4)] : texto.Split(' ')[0];
    }

    private static string? Fabricante(string? arquivo)
    {
        if (string.IsNullOrEmpty(arquivo) || !Path.IsPathFullyQualified(arquivo) || arquivo.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null; // caminhos de rede não são abertos
        }

        try
        {
            return File.Exists(arquivo) ? FileVersionInfo.GetVersionInfo(arquivo).CompanyName : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? AlvoDoAtalho(string atalho)
    {
        var tipo = Type.GetTypeFromProgID("WScript.Shell");
        if (tipo is null)
        {
            return null;
        }

        try
        {
            dynamic shell = Activator.CreateInstance(tipo)!;
            string alvo = shell.CreateShortcut(atalho).TargetPath;
            return string.IsNullOrEmpty(alvo) ? null : alvo;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
