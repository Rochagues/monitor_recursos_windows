using System.Runtime.InteropServices;
using System.Text;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows.Nativo;

namespace PainelPC.Windows.Coleta;

/// <summary>Lê todos os processos em uma única chamada, sem precisar de administrador.</summary>
public sealed class ColetorDeProcessos : IDisposable
{
    private IntPtr _buffer;
    private int _tamanho = 512 * 1024;

    public ColetorDeProcessos() => _buffer = Marshal.AllocHGlobal(_tamanho);

    public IReadOnlyList<ProcessoBruto> Ler()
    {
        uint status;
        while ((status = Api.NtQuerySystemInformation(Api.SystemProcessInformation, _buffer, _tamanho, out var necessario))
               == Api.StatusInfoLengthMismatch)
        {
            _tamanho = Math.Max(necessario + 64 * 1024, _tamanho * 2);
            _buffer = Marshal.ReAllocHGlobal(_buffer, _tamanho);
        }

        if (status != 0)
        {
            throw new InvalidOperationException($"NtQuerySystemInformation falhou: 0x{status:X8}");
        }

        var lista = new List<ProcessoBruto>(256);
        var atual = _buffer;
        while (true)
        {
            // Deslocamentos de SYSTEM_PROCESS_INFORMATION em 64 bits.
            var pid = (int)Marshal.ReadInt64(atual, 0x50);
            var tamanhoNome = (ushort)Marshal.ReadInt16(atual, 0x38);
            var ponteiroNome = Marshal.ReadIntPtr(atual, 0x40);
            var nome = ponteiroNome == IntPtr.Zero ? "" : Marshal.PtrToStringUni(ponteiroNome, tamanhoNome / 2);

            if (pid != 0) // o "processo ocioso" não é um processo
            {
                lista.Add(new ProcessoBruto(
                    Pid: pid,
                    PidPai: (int)Marshal.ReadInt64(atual, 0x58),
                    Nome: nome.Length > 0 ? nome : "System",
                    CriadoEm: Marshal.ReadInt64(atual, 0x20),
                    TempoCpu: Marshal.ReadInt64(atual, 0x28) + Marshal.ReadInt64(atual, 0x30),
                    ConjuntoPrivado: Marshal.ReadInt64(atual, 0x08),
                    Confirmada: Marshal.ReadInt64(atual, 0xC8),
                    BytesEs: Marshal.ReadInt64(atual, 0xE8) + Marshal.ReadInt64(atual, 0xF0) + Marshal.ReadInt64(atual, 0xF8),
                    Threads: Marshal.ReadInt32(atual, 0x04),
                    Handles: Marshal.ReadInt32(atual, 0x60),
                    Sessao: Marshal.ReadInt32(atual, 0x64)));
            }

            var proximo = Marshal.ReadInt32(atual, 0);
            if (proximo == 0)
            {
                return lista;
            }

            atual += proximo;
        }
    }

    public void Dispose()
    {
        Marshal.FreeHGlobal(_buffer);
        _buffer = IntPtr.Zero;
    }
}

/// <summary>Descobre o caminho do executável, inclusive de serviços, sem administrador.</summary>
public sealed class LocalizadorDeCaminhos
{
    private readonly List<(string Dispositivo, string Unidade)> _unidades = MapearUnidades();

    public string? Caminho(int pid)
    {
        using (var processo = Api.OpenProcess(Api.ProcessQueryLimitedInformation, false, pid))
        {
            if (!processo.IsInvalid)
            {
                var nome = new StringBuilder(1024);
                var tamanho = nome.Capacity;
                if (Api.QueryFullProcessImageNameW(processo, 0, nome, ref tamanho))
                {
                    return nome.ToString();
                }
            }
        }

        return PeloNucleo(pid);
    }

    private string? PeloNucleo(int pid)
    {
        const int Capacidade = 2048;
        var buffer = Marshal.AllocHGlobal(Capacidade);
        try
        {
            var info = new Api.ProcessIdInformation
            {
                ProcessId = pid,
                ImageName = new Api.UnicodeString { MaximumLength = Capacidade, Buffer = buffer },
            };
            var status = Api.NtQueryProcessImage(
                Api.SystemProcessIdInformation, ref info, Marshal.SizeOf<Api.ProcessIdInformation>(), IntPtr.Zero);
            if (status != 0 || info.ImageName.Length == 0)
            {
                return null;
            }

            var caminho = Marshal.PtrToStringUni(buffer, info.ImageName.Length / 2);
            foreach (var (dispositivo, unidade) in _unidades)
            {
                if (caminho.StartsWith(dispositivo + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return unidade + caminho[dispositivo.Length..];
                }
            }

            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static List<(string, string)> MapearUnidades()
    {
        var lista = new List<(string, string)>();
        foreach (var unidade in Environment.GetLogicalDrives())
        {
            var letra = unidade.TrimEnd('\\');
            var destino = new StringBuilder(512);
            if (Api.QueryDosDeviceW(letra, destino, destino.Capacity) != 0)
            {
                lista.Add((destino.ToString(), letra));
            }
        }

        return lista;
    }
}

public static class Janelas
{
    /// <summary>Processos com pelo menos uma janela visível e com título.</summary>
    public static HashSet<int> ProcessosComJanela()
    {
        var pids = new HashSet<int>();
        Api.EnumWindows(
            (janela, _) =>
            {
                if (Api.IsWindowVisible(janela) && Api.GetWindowTextLengthW(janela) > 0)
                {
                    Api.GetWindowThreadProcessId(janela, out var pid);
                    pids.Add(pid);
                }

                return true;
            },
            IntPtr.Zero);
        return pids;
    }
}
