using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Win32.SafeHandles;
using PainelPC.Core.Monitoramento;

// Coletor somente leitura de disco e rede por processo (ETW). Não recebe comandos.
// A execução de ações entra na fase (d).
if (args is not ["--coleta", var nome, var textoDoPai]
    || !nome.StartsWith("PainelPC-", StringComparison.Ordinal)
    || !int.TryParse(textoDoPai, NumberStyles.None, CultureInfo.InvariantCulture, out var pidDoPai))
{
    return 2;
}

// Identification: o dono do canal não pode agir usando a identidade elevada deste processo.
using var canal = new NamedPipeClientStream(
    ".", nome, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification);
canal.Connect(30_000);
if (!Nativo.GetNamedPipeServerProcessId(canal.SafePipeHandle, out var servidor) || servidor != pidDoPai)
{
    return 3;
}

using var pai = Process.GetProcessById(pidDoPai);
using var escritor = new StreamWriter(canal) { AutoFlush = true };
var trava = new Lock();
var consumo = new Dictionary<int, (long Disco, long Rede)>();

void Somar(int pid, long disco, long rede)
{
    if (pid < 0)
    {
        return;
    }

    lock (trava)
    {
        var atual = consumo.GetValueOrDefault(pid);
        consumo[pid] = (atual.Disco + disco, atual.Rede + rede);
    }
}

try
{
    using var sessao = new TraceEventSession("PainelPC-Coleta") { StopOnDispose = true };
    sessao.EnableKernelProvider(
        KernelTraceEventParser.Keywords.Process
        | KernelTraceEventParser.Keywords.Thread
        | KernelTraceEventParser.Keywords.DiskIO
        | KernelTraceEventParser.Keywords.DiskIOInit
        | KernelTraceEventParser.Keywords.NetworkTCPIP);

    var nucleo = sessao.Source.Kernel;
    nucleo.DiskIORead += d => Somar(d.ProcessID, d.TransferSize, 0);
    nucleo.DiskIOWrite += d => Somar(d.ProcessID, d.TransferSize, 0);
    nucleo.TcpIpSend += d => Somar(d.ProcessID, 0, d.size);
    nucleo.TcpIpRecv += d => Somar(d.ProcessID, 0, d.size);
    nucleo.TcpIpSendIPV6 += d => Somar(d.ProcessID, 0, d.size);
    nucleo.TcpIpRecvIPV6 += d => Somar(d.ProcessID, 0, d.size);
    nucleo.UdpIpSend += d => Somar(d.ProcessID, 0, d.size);
    nucleo.UdpIpRecv += d => Somar(d.ProcessID, 0, d.size);
    nucleo.UdpIpSendIPV6 += d => Somar(d.ProcessID, 0, d.size);
    nucleo.UdpIpRecvIPV6 += d => Somar(d.ProcessID, 0, d.size);

    var eventos = new Thread(() => sessao.Source.Process()) { IsBackground = true };
    eventos.Start();

    // Encerra quando o aplicativo fecha ou larga o canal.
    while (!pai.WaitForExit(1000))
    {
        List<ConsumoDetalhado> itens;
        lock (trava)
        {
            itens = consumo.Select(c => new ConsumoDetalhado(c.Key, c.Value.Disco, c.Value.Rede)).ToList();
            consumo.Clear();
        }

        escritor.WriteLine(JsonSerializer.Serialize(new PacoteDetalhado(itens)));
    }

    return 0;
}
catch (IOException)
{
    return 0; // canal fechado pelo aplicativo
}
catch (Exception e)
{
    try
    {
        escritor.WriteLine(JsonSerializer.Serialize(new PacoteDetalhado([], e.Message)));
    }
    catch (IOException)
    {
        // O aplicativo já fechou o canal.
    }

    return 1;
}

internal static class Nativo
{
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetNamedPipeServerProcessId(SafePipeHandle canal, out int pid);
}
