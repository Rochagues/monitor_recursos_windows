namespace PainelPC.Core;

/// <summary>Onde o aplicativo guarda o banco e os logs.</summary>
public sealed class CaminhosDoApp
{
    public CaminhosDoApp(string pastaDeDados)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDeDados);
        PastaDeDados = pastaDeDados;
    }

    public string PastaDeDados { get; }

    public string PastaDeLogs => Path.Combine(PastaDeDados, "logs");

    public string ArquivoDoBanco => Path.Combine(PastaDeDados, "painelpc.db");

    /// <summary>%LOCALAPPDATA%\PainelPC</summary>
    public static CaminhosDoApp DoUsuarioAtual()
    {
        var local = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);

        // Sem esta checagem, um caminho vazio faria os dados irem para a pasta atual.
        if (string.IsNullOrEmpty(local))
        {
            throw new InvalidOperationException("Não foi possível localizar a pasta de dados do usuário.");
        }

        return new CaminhosDoApp(Path.Combine(local, "PainelPC"));
    }
}
