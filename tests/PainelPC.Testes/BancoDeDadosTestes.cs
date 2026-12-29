using Microsoft.Data.Sqlite;
using PainelPC.Data;

namespace PainelPC.Testes;

public sealed class BancoDeDadosTestes : IDisposable
{
    private readonly PastaTemporaria _pasta = new();
    private readonly BancoDeDados _banco;

    public BancoDeDadosTestes() =>
        _banco = new BancoDeDados(Path.Combine(_pasta.Caminho, "sub", "teste.db"));

    public void Dispose() => _pasta.Dispose();

    [Fact]
    public void Inicializar_cria_todas_as_tabelas_do_plano()
    {
        _banco.Inicializar();

        string[] esperadas =
        [
            "acao", "agregado_1h", "agregado_1min", "amostra_10s", "amostra_sistema", "aplicativo",
            "calculo_nota", "classificacao", "executavel", "ignorado", "item_inicializacao", "log",
            "plano", "regra_usuario", "servico", "sessao_processo",
        ];
        using var conexao = _banco.Abrir();
        using var comando = conexao.CreateCommand();
        comando.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
        using var leitor = comando.ExecuteReader();
        var tabelas = new List<string>();
        while (leitor.Read())
        {
            tabelas.Add(leitor.GetString(0));
        }

        Assert.Equal(esperadas, tabelas);
        Assert.Equal(BancoDeDados.VersaoDoEsquema, _banco.LerVersao());
        Assert.Equal("wal", Consultar("PRAGMA journal_mode;"));
    }

    [Fact]
    public void Inicializar_de_novo_preserva_os_dados()
    {
        _banco.Inicializar();
        Executar("INSERT INTO aplicativo (chave, nome) VALUES ('a', 'A');");

        _banco.Inicializar();

        Assert.Equal(1L, Consultar("SELECT COUNT(*) FROM aplicativo;"));
    }

    [Fact]
    public void Banco_de_versao_mais_nova_e_recusado_sem_alteracao()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_banco.Arquivo)!);
        Executar("PRAGMA user_version = 999;");

        Assert.Throws<BancoMaisNovoException>(_banco.Inicializar);

        Assert.Equal(999, _banco.LerVersao());
        Assert.Equal(0L, Consultar("SELECT COUNT(*) FROM sqlite_master;"));
        Assert.Equal("delete", Consultar("PRAGMA journal_mode;"));
    }

    [Fact]
    public void Chaves_estrangeiras_sao_exigidas()
    {
        _banco.Inicializar();

        var erro = Assert.Throws<SqliteException>(() =>
            Executar("INSERT INTO amostra_10s (instante, aplicativo_id) VALUES (1, 42);"));

        Assert.Equal(19, erro.SqliteErrorCode);
    }

    [Fact]
    public void Metrica_sem_medicao_fica_nula_e_nao_zero()
    {
        _banco.Inicializar();
        Executar("INSERT INTO aplicativo (id, chave, nome) VALUES (1, 'a', 'A');");

        Executar("INSERT INTO amostra_10s (instante, aplicativo_id, cpu) VALUES (1, 1, 2.5);");

        Assert.Equal(DBNull.Value, Consultar("SELECT rede_bytes FROM amostra_10s;"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Nota_fora_de_0_a_100_e_recusada(int valor)
    {
        _banco.Inicializar();

        Assert.Throws<SqliteException>(() => Executar(
            "INSERT INTO calculo_nota (instante, area, valor, versao_formula, janela_inicio, janela_fim, " +
            $"detalhes_json) VALUES (1, 'cpu', {valor}, 1, 0, 1, '{{}}');"));
    }

    private void Executar(string sql)
    {
        using var conexao = _banco.Abrir();
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }

    private object? Consultar(string sql)
    {
        using var conexao = _banco.Abrir();
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
