namespace PainelPC.Core.Monitoramento;

public static class Agrupamento
{
    /// <summary>
    /// Fora da pasta do Windows, junta os executáveis da mesma pasta e do mesmo fabricante.
    /// Dentro dela (ou sem fabricante), cada caminho é um aplicativo, para não juntar o sistema todo.
    /// </summary>
    public static string Chave(string? caminho, string? fabricante, string nome, bool doWindows)
    {
        if (string.IsNullOrEmpty(caminho))
        {
            return "nome:" + nome.ToUpperInvariant();
        }

        var corte = caminho.LastIndexOf('\\');
        if (doWindows || string.IsNullOrWhiteSpace(fabricante) || corte <= 0)
        {
            return "exe:" + caminho.ToUpperInvariant();
        }

        return $"app:{caminho[..corte].ToUpperInvariant()}|{fabricante.Trim().ToUpperInvariant()}";
    }

    public static bool EstaNaPasta(string? caminho, string pasta) =>
        !string.IsNullOrEmpty(caminho)
        && caminho.StartsWith(pasta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
