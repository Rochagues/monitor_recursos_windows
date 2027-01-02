using System.Runtime.InteropServices;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows.Nativo;

namespace PainelPC.Windows.Coleta;

/// <summary>Totais da máquina e uso de GPU. A primeira leitura não tem taxas.</summary>
public sealed class ColetorDeTotais : IDisposable
{
    private readonly Contadores _contadores = new();
    private readonly IntPtr _disco;
    private readonly IntPtr _ocioso;
    private readonly IntPtr _fila;
    private readonly IntPtr _latencia;
    private readonly IntPtr _gpu;
    private (long Ocioso, long Total)? _cpuAnterior;
    private Dictionary<ulong, long>? _redeAnterior;

    public ColetorDeTotais()
    {
        _disco = _contadores.Adicionar(@"\PhysicalDisk(_Total)\Disk Bytes/sec");
        _ocioso = _contadores.Adicionar(@"\PhysicalDisk(_Total)\% Idle Time");
        _fila = _contadores.Adicionar(@"\PhysicalDisk(_Total)\Avg. Disk Queue Length");
        _latencia = _contadores.Adicionar(@"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer");
        _gpu = _contadores.Adicionar(@"\GPU Engine(*)\Utilization Percentage");
    }

    public (Totais Totais, IReadOnlyDictionary<int, double>? GpuPorProcesso) Ler(TimeSpan intervalo)
    {
        _contadores.Coletar();
        var instancias = _contadores.Instancias(_gpu);
        var gpu = instancias is { Count: > 0 } ? UsoDeGpu.Calcular(instancias) : null;

        var memoria = new Api.MemoryStatusEx { Length = (uint)Marshal.SizeOf<Api.MemoryStatusEx>() };
        var temMemoria = Api.GlobalMemoryStatusEx(ref memoria);

        var totais = new Totais
        {
            Cpu = LerCpu(),
            RamTotal = temMemoria ? (long)memoria.TotalPhys : null,
            RamUsada = temMemoria ? (long)(memoria.TotalPhys - memoria.AvailPhys) : null,
            DiscoPorSegundo = _contadores.Valor(_disco),
            DiscoAtivo = _contadores.Valor(_ocioso) is { } ocioso ? Math.Clamp(100 - ocioso, 0, 100) : null,
            DiscoFila = _contadores.Valor(_fila),
            DiscoLatenciaMs = _contadores.Valor(_latencia) * 1000,
            RedePorSegundo = LerRede(intervalo),
            Gpu = gpu?.Total,
            EspacoLivre = LerEspacoLivre(),
        };

        return (totais, gpu?.PorProcesso);
    }

    private double? LerCpu()
    {
        if (!Api.GetSystemTimes(out var ocioso, out var nucleo, out var usuario))
        {
            return null;
        }

        var total = nucleo + usuario; // o tempo de núcleo inclui o ocioso
        var anterior = _cpuAnterior;
        _cpuAnterior = (ocioso, total);
        return anterior is { } a && total > a.Total
            ? Math.Clamp(100.0 * (total - a.Total - (ocioso - a.Ocioso)) / (total - a.Total), 0, 100)
            : null;
    }

    /// <summary>Soma só as placas físicas, para não contar duas vezes o tráfego de VPN e adaptadores virtuais.</summary>
    private double? LerRede(TimeSpan intervalo)
    {
        if (Api.GetIfTable2(out var tabela) != 0)
        {
            return null;
        }

        try
        {
            const int Tamanho = 1352; // MIB_IF_ROW2
            var quantidade = Marshal.ReadInt32(tabela);
            var atual = new Dictionary<ulong, long>();
            for (var i = 0; i < quantidade; i++)
            {
                var linha = tabela + 8 + i * Tamanho;
                if ((Marshal.ReadByte(linha, 1152) & 1) == 0) // HardwareInterface
                {
                    continue;
                }

                atual[(ulong)Marshal.ReadInt64(linha)] = Marshal.ReadInt64(linha, 1208) + Marshal.ReadInt64(linha, 1280);
            }

            var anterior = _redeAnterior;
            _redeAnterior = atual;
            if (anterior is null || intervalo <= TimeSpan.Zero)
            {
                return null;
            }

            var bytes = atual.Sum(p => anterior.TryGetValue(p.Key, out var a) ? Math.Max(0, p.Value - a) : 0);
            return bytes / intervalo.TotalSeconds;
        }
        finally
        {
            Api.FreeMibTable(tabela);
        }
    }

    private static long? LerEspacoLivre()
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose() => _contadores.Dispose();
}
