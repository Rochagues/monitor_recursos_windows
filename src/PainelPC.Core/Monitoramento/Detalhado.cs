namespace PainelPC.Core.Monitoramento;

/// <summary>Mensagens do coletor elevado: uma por linha, em JSON. Os bytes são os do intervalo.</summary>
public sealed record ConsumoDetalhado(int Pid, long Disco, long Rede);

public sealed record PacoteDetalhado(IReadOnlyList<ConsumoDetalhado> Processos, string? Erro = null);

/// <summary>Acumula os pacotes do coletor entre duas amostras do aplicativo.</summary>
public sealed class AcumuladorDetalhado
{
    private readonly Lock _trava = new();
    private Dictionary<int, (long Disco, long Rede)> _bytes = [];

    public void Somar(PacoteDetalhado pacote)
    {
        lock (_trava)
        {
            foreach (var item in pacote.Processos)
            {
                var atual = _bytes.GetValueOrDefault(item.Pid);
                _bytes[item.Pid] = (atual.Disco + item.Disco, atual.Rede + item.Rede);
            }
        }
    }

    public IReadOnlyDictionary<int, (long Disco, long Rede)> Retirar()
    {
        lock (_trava)
        {
            var retorno = _bytes;
            _bytes = [];
            return retorno;
        }
    }
}
