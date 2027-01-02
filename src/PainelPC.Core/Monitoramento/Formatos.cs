using System.Globalization;

namespace PainelPC.Core.Monitoramento;

/// <summary>Textos em pt-BR, nas mesmas unidades do Gerenciador de Tarefas.</summary>
public static class Formatos
{
    public const string NaoDisponivel = "não disponível";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Percentual(double? valor) =>
        valor is null ? NaoDisponivel : valor.Value.ToString("N1", PtBr) + "%";

    public static string Memoria(long? bytes) =>
        bytes is null ? NaoDisponivel : (bytes.Value / 1048576.0).ToString("N1", PtBr) + " MB";

    public static string MemoriaGrande(long? bytes) =>
        bytes is null ? NaoDisponivel : (bytes.Value / 1073741824.0).ToString("N1", PtBr) + " GB";

    public static string Disco(double? bytesPorSegundo) =>
        bytesPorSegundo is null ? NaoDisponivel : (bytesPorSegundo.Value / 1048576.0).ToString("N1", PtBr) + " MB/s";

    /// <summary>Em megabits por segundo (1 Mbps = 1.000.000 bits).</summary>
    public static string Rede(double? bytesPorSegundo) =>
        bytesPorSegundo is null ? NaoDisponivel : (bytesPorSegundo.Value * 8 / 1_000_000.0).ToString("N1", PtBr) + " Mbps";

    public static string Numero(double? valor, string unidade = "") =>
        valor is null ? NaoDisponivel : valor.Value.ToString("N1", PtBr) + unidade;
}
