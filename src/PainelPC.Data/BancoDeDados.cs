using System.Globalization;
using Microsoft.Data.Sqlite;

namespace PainelPC.Data;

/// <summary>Abre o banco local e aplica as migrações pendentes.</summary>
public sealed class BancoDeDados
{
    private readonly string _textoDeConexao;

    public BancoDeDados(string arquivo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(arquivo);
        Arquivo = Path.GetFullPath(arquivo);
        _textoDeConexao = new SqliteConnectionStringBuilder
        {
            DataSource = Arquivo,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            // Sem pool, o arquivo é liberado assim que a conexão fecha.
            Pooling = false,
        }.ToString();
    }

    public string Arquivo { get; }

    public static int VersaoDoEsquema => Migracoes.Todas.Count;

    public SqliteConnection Abrir()
    {
        var conexao = new SqliteConnection(_textoDeConexao);
        conexao.Open();
        return conexao;
    }

    public void Inicializar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Arquivo)!);
        using var conexao = Abrir();

        // A versão é conferida antes de qualquer escrita, para não tocar em um banco mais novo.
        RecusarVersaoMaisNova(LerVersao(conexao));
        Executar(conexao, "PRAGMA journal_mode = WAL;");

        // A transação é imediata: duas instâncias não migram o banco ao mesmo tempo.
        using var transacao = conexao.BeginTransaction();
        var atual = LerVersao(conexao, transacao);
        RecusarVersaoMaisNova(atual);
        for (var versao = atual; versao < VersaoDoEsquema; versao++)
        {
            Executar(conexao, Migracoes.Todas[versao], transacao);
            Executar(
                conexao,
                string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {versao + 1};"),
                transacao);
        }

        transacao.Commit();
    }

    public int LerVersao()
    {
        using var conexao = Abrir();
        return LerVersao(conexao);
    }

    private static void RecusarVersaoMaisNova(int versao)
    {
        if (versao > VersaoDoEsquema)
        {
            throw new BancoMaisNovoException(versao, VersaoDoEsquema);
        }
    }

    private static int LerVersao(SqliteConnection conexao, SqliteTransaction? transacao = null)
    {
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(comando.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void Executar(SqliteConnection conexao, string sql, SqliteTransaction? transacao = null)
    {
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }
}

public sealed class BancoMaisNovoException(int versaoDoBanco, int versaoSuportada)
    : InvalidOperationException(
        $"O banco está na versão {versaoDoBanco}, mais nova que a suportada ({versaoSuportada}). " +
        "Atualize o PainelPC.");
