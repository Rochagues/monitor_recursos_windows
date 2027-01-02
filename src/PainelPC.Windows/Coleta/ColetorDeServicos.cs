using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows.Nativo;

namespace PainelPC.Windows.Coleta;

public static class ColetorDeServicos
{
    /// <summary>Somente os serviços em execução, para saber o que cada processo hospeda.</summary>
    public static Dictionary<int, List<string>> PorProcesso()
    {
        var mapa = new Dictionary<int, List<string>>();
        foreach (var (nome, exibicao, _, pid) in Enumerar())
        {
            if (pid > 0)
            {
                if (!mapa.TryGetValue(pid, out var lista))
                {
                    mapa[pid] = lista = [];
                }

                lista.Add($"{exibicao} ({nome})");
            }
        }

        return mapa;
    }

    public static IReadOnlyList<Servico> Listar()
    {
        var lista = new List<Servico>();
        foreach (var (nome, exibicao, estado, pid) in Enumerar())
        {
            using var chave = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{nome}");
            var inicio = chave?.GetValue("Start") as int?;
            var atrasado = chave?.GetValue("DelayedAutostart") as int? == 1;
            lista.Add(new Servico(
                nome,
                exibicao,
                TextoDoEstado(estado),
                inicio switch
                {
                    0 => "Inicialização do sistema (boot)",
                    1 => "Sistema",
                    2 => atrasado ? "Automático (atrasado)" : "Automático",
                    3 => "Manual",
                    4 => "Desativado",
                    _ => Formatos.NaoDisponivel,
                },
                pid > 0 ? pid : null,
                chave?.GetValue("ObjectName") as string,
                chave?.GetValue("ImagePath") as string,
                chave?.GetValue("DependOnService") is string[] dependencias ? string.Join(", ", dependencias) : null,
                Resolver(chave?.GetValue("Description") as string)));
        }

        return lista;
    }

    /// <summary>Descrições do tipo "@arquivo.dll,-100" são resolvidas no idioma do Windows.</summary>
    private static string? Resolver(string? texto)
    {
        if (string.IsNullOrEmpty(texto) || texto[0] != '@')
        {
            return texto;
        }

        var destino = new StringBuilder(2048);
        return Api.SHLoadIndirectString(texto, destino, destino.Capacity, IntPtr.Zero) == 0 ? destino.ToString() : null;
    }

    private static string TextoDoEstado(int estado) => estado switch
    {
        1 => "Parado",
        2 => "Iniciando",
        3 => "Parando",
        4 => "Em execução",
        5 => "Continuando",
        6 => "Pausando",
        7 => "Pausado",
        _ => Formatos.NaoDisponivel,
    };

    private static List<(string Nome, string Exibicao, int Estado, int Pid)> Enumerar()
    {
        const uint Conectar = 0x1, Listar = 0x4, Win32 = 0x30, Todos = 3;
        const int Tamanho = 256 * 1024, TamanhoDaLinha = 56; // ENUM_SERVICE_STATUS_PROCESSW
        var lista = new List<(string, string, int, int)>();
        var gerenciador = Api.OpenSCManagerW(null, null, Conectar | Listar);
        if (gerenciador == IntPtr.Zero)
        {
            return lista;
        }

        var buffer = Marshal.AllocHGlobal(Tamanho);
        try
        {
            var retomar = 0;
            bool completo;
            do
            {
                completo = Api.EnumServicesStatusExW(
                    gerenciador, 0, Win32, Todos, buffer, Tamanho, out _, out var quantidade, ref retomar, null);
                if (!completo && Marshal.GetLastWin32Error() != 234) // ERROR_MORE_DATA
                {
                    break;
                }

                for (var i = 0; i < quantidade; i++)
                {
                    var linha = buffer + i * TamanhoDaLinha;
                    lista.Add((
                        Marshal.PtrToStringUni(Marshal.ReadIntPtr(linha, 0)) ?? "",
                        Marshal.PtrToStringUni(Marshal.ReadIntPtr(linha, 8)) ?? "",
                        Marshal.ReadInt32(linha, 20),
                        Marshal.ReadInt32(linha, 44)));
                }
            }
            while (!completo);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            Api.CloseServiceHandle(gerenciador);
        }

        return lista;
    }
}
