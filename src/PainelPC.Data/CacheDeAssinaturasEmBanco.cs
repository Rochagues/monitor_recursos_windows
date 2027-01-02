using System.Globalization;
using PainelPC.Core.Monitoramento;

namespace PainelPC.Data;

/// <summary>
/// Assinaturas já verificadas, por caminho, tamanho e data. A entrada vale por 7 dias,
/// para que mudanças na confiança do certificado sejam percebidas.
/// </summary>
public sealed class CacheDeAssinaturasEmBanco(BancoDeDados banco, TimeProvider? relogio = null)
{
    private static readonly TimeSpan Validade = TimeSpan.FromDays(7);
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    public Assinatura? Obter(string caminho, long tamanho, DateTime modificadoEm)
    {
        using var conexao = banco.Abrir();
        using var comando = conexao.CreateCommand();
        comando.CommandText =
            "SELECT assinatura_estado, assinante FROM executavel " +
            "WHERE caminho = $c AND tamanho = $t AND modificado_em = $m;";
        comando.Parameters.AddWithValue("$c", caminho);
        comando.Parameters.AddWithValue("$t", tamanho);
        comando.Parameters.AddWithValue("$m", Milissegundos(modificadoEm));
        using var leitor = comando.ExecuteReader();
        if (!leitor.Read() || leitor.IsDBNull(0))
        {
            return null;
        }

        // Formato: "Estado|verificado_em|catalogo"
        var partes = leitor.GetString(0).Split('|');
        if (partes.Length != 3
            || !Enum.TryParse<EstadoAssinatura>(partes[0], out var estado)
            || !long.TryParse(partes[1], CultureInfo.InvariantCulture, out var verificado)
            || _relogio.GetUtcNow() - DateTimeOffset.FromUnixTimeMilliseconds(verificado) > Validade)
        {
            return null;
        }

        return new Assinatura(estado, leitor.IsDBNull(1) ? null : leitor.GetString(1), partes[2] == "1");
    }

    public void Guardar(
        string caminho, long tamanho, DateTime modificadoEm, Assinatura assinatura, string? fabricante, string? versao)
    {
        // Falhas temporárias de leitura não são guardadas.
        if (assinatura.Estado is EstadoAssinatura.Verificando or EstadoAssinatura.NaoDisponivel)
        {
            return;
        }

        using var conexao = banco.Abrir();
        using var transacao = conexao.BeginTransaction();
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText =
            "INSERT OR IGNORE INTO aplicativo (chave, nome, fabricante) VALUES ($chave, $nome, $f);" +
            "INSERT INTO executavel (aplicativo_id, caminho, tamanho, modificado_em, assinatura_estado, assinante, versao) " +
            "VALUES ((SELECT id FROM aplicativo WHERE chave = $chave), $c, $t, $m, $e, $a, $v) " +
            "ON CONFLICT (caminho, tamanho, modificado_em) DO UPDATE SET " +
            "assinatura_estado = excluded.assinatura_estado, assinante = excluded.assinante;";
        var estado = string.Create(CultureInfo.InvariantCulture,
            $"{assinatura.Estado}|{_relogio.GetUtcNow().ToUnixTimeMilliseconds()}|{(assinatura.PorCatalogo ? 1 : 0)}");
        comando.Parameters.AddWithValue("$chave", "arquivo:" + caminho.ToUpperInvariant());
        comando.Parameters.AddWithValue("$nome", caminho[(caminho.LastIndexOf('\\') + 1)..]);
        comando.Parameters.AddWithValue("$f", (object?)fabricante ?? DBNull.Value);
        comando.Parameters.AddWithValue("$c", caminho);
        comando.Parameters.AddWithValue("$t", tamanho);
        comando.Parameters.AddWithValue("$m", Milissegundos(modificadoEm));
        comando.Parameters.AddWithValue("$e", estado);
        comando.Parameters.AddWithValue("$a", (object?)assinatura.Assinante ?? DBNull.Value);
        comando.Parameters.AddWithValue("$v", (object?)versao ?? DBNull.Value);
        comando.ExecuteNonQuery();
        transacao.Commit();
    }

    private static long Milissegundos(DateTime utc) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
