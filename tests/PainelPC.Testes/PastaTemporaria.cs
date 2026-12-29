namespace PainelPC.Testes;

internal sealed class PastaTemporaria : IDisposable
{
    public string Caminho { get; } = Directory.CreateTempSubdirectory("painelpc-").FullName;

    public void Dispose() => Directory.Delete(Caminho, recursive: true);
}
