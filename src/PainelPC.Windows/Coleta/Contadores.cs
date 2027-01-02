using System.Globalization;
using System.Runtime.InteropServices;
using PainelPC.Windows.Nativo;

namespace PainelPC.Windows.Coleta;

/// <summary>
/// Contadores de desempenho pelos nomes em inglês (os nomes mudam com o idioma do Windows).
/// Contador inexistente devolve nulo ("não disponível").
/// </summary>
internal sealed class Contadores : IDisposable
{
    private readonly IntPtr _consulta;
    private bool _coletou;

    public Contadores()
    {
        if (Api.PdhOpenQueryW(null, IntPtr.Zero, out _consulta) != 0)
        {
            _consulta = IntPtr.Zero;
        }
    }

    public IntPtr Adicionar(string caminho) =>
        _consulta != IntPtr.Zero && Api.PdhAddEnglishCounterW(_consulta, caminho, IntPtr.Zero, out var contador) == 0
            ? contador
            : IntPtr.Zero;

    public void Coletar() => _coletou = _consulta != IntPtr.Zero && Api.PdhCollectQueryData(_consulta) == 0;

    public double? Valor(IntPtr contador) =>
        _coletou && contador != IntPtr.Zero
        && Api.PdhGetFormattedCounterValue(contador, Api.PdhFmtDouble, out _, out var valor) == 0
        && valor.Status <= 1
            ? valor.Value
            : null;

    /// <summary>Todas as instâncias de um contador com curinga, ou nulo se não houver.</summary>
    public List<(string Instancia, double Valor)>? Instancias(IntPtr contador)
    {
        if (!_coletou || contador == IntPtr.Zero)
        {
            return null;
        }

        const uint Formato = Api.PdhFmtDouble | Api.PdhFmtNoCap100;
        var tamanho = 0;
        if (Api.PdhGetFormattedCounterArrayW(contador, Formato, ref tamanho, out _, IntPtr.Zero) != Api.PdhMoreData)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(tamanho);
        try
        {
            if (Api.PdhGetFormattedCounterArrayW(contador, Formato, ref tamanho, out var quantidade, buffer) != 0)
            {
                return null;
            }

            var passo = Marshal.SizeOf<Api.PdhItem>();
            var lista = new List<(string, double)>(quantidade);
            for (var i = 0; i < quantidade; i++)
            {
                var item = Marshal.PtrToStructure<Api.PdhItem>(buffer + i * passo);
                if (item.Value.Status <= 1)
                {
                    lista.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Value));
                }
            }

            return lista;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_consulta != IntPtr.Zero)
        {
            _ = Api.PdhCloseQuery(_consulta);
        }
    }
}

public sealed record UsoDeGpu(double? Total, IReadOnlyDictionary<int, double> PorProcesso)
{
    /// <summary>
    /// Mesma regra do Gerenciador de Tarefas: soma por motor e usa o motor mais ocupado.
    /// As instâncias têm a forma "pid_123_luid_..._phys_0_eng_0_engtype_3D".
    /// </summary>
    public static UsoDeGpu Calcular(IReadOnlyList<(string Instancia, double Valor)> instancias)
    {
        var porMotor = new Dictionary<string, double>(StringComparer.Ordinal);
        var porProcessoEMotor = new Dictionary<(int, string), double>();
        foreach (var (instancia, valor) in instancias)
        {
            var inicioLuid = instancia.IndexOf("_luid_", StringComparison.Ordinal);
            if (!instancia.StartsWith("pid_", StringComparison.Ordinal) || inicioLuid < 4
                || !int.TryParse(instancia.AsSpan(4, inicioLuid - 4), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
            {
                continue;
            }

            var motor = instancia[inicioLuid..];
            porMotor[motor] = porMotor.GetValueOrDefault(motor) + valor;
            porProcessoEMotor[(pid, motor)] = porProcessoEMotor.GetValueOrDefault((pid, motor)) + valor;
        }

        var porProcesso = new Dictionary<int, double>();
        foreach (var ((pid, _), valor) in porProcessoEMotor)
        {
            porProcesso[pid] = Math.Min(100, Math.Max(porProcesso.GetValueOrDefault(pid), valor));
        }

        return new UsoDeGpu(porMotor.Count == 0 ? null : Math.Min(100, porMotor.Values.Max()), porProcesso);
    }
}
