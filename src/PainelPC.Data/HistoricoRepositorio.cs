using System.Globalization;
using Microsoft.Data.Sqlite;
using PainelPC.Core.Historico;

namespace PainelPC.Data;

/// <summary>Consumo de um aplicativo em uma janela de 10 s. Taxas em bytes por segundo.</summary>
public sealed record AmostraDeApp(
    string Chave, string Nome, string? Fabricante, string? Pasta,
    double? Cpu, long? Confirmada, long? ConjuntoPrivado,
    double? Es, double? Disco, double? Rede, double? Gpu);

public sealed record AmostraDeSistema(
    double? Cpu, long? RamUsada, long? RamTotal, double? Es, double? Disco, double? Rede, double? Gpu,
    double? DiscoFila, double? DiscoLatenciaMs, long? EspacoLivre);

public sealed record PontoDeSistema(DateTimeOffset Instante, double? Cpu, double? RamUsada);

public sealed record AplicativoNoHistorico(string Chave, string Nome, Resumo Resumo, IReadOnlyList<Ponto> Pontos);

/// <summary>
/// Grava e consulta o histórico. A coluna ram_privada guarda a memória confirmada e
/// ram_conjunto guarda o conjunto de trabalho privado.
/// </summary>
public sealed class HistoricoRepositorio(BancoDeDados banco)
{
    public static readonly TimeSpan RetencaoBruta = TimeSpan.FromHours(24);
    public static readonly TimeSpan RetencaoPorMinuto = TimeSpan.FromDays(30);
    public static readonly TimeSpan RetencaoPorHora = TimeSpan.FromDays(365);
    public const long TamanhoMaximo = 500L * 1024 * 1024;

    private const long Minuto = 60_000;
    private const long Hora = 3_600_000;

    private static readonly string[] Metricas =
        ["cpu", "ram_privada", "ram_conjunto", "es_bytes", "disco_bytes", "rede_bytes", "gpu"];

    private readonly Dictionary<string, long> _ids = new(StringComparer.Ordinal);

    public void Gravar(DateTimeOffset instante, IReadOnlyList<AmostraDeApp> aplicativos, AmostraDeSistema sistema)
    {
        var ms = instante.ToUnixTimeMilliseconds();
        using var conexao = banco.Abrir();
        using var transacao = conexao.BeginTransaction();

        Executar(conexao, transacao,
            "INSERT OR REPLACE INTO amostra_sistema (instante, cpu, ram_usada, ram_total, es_bytes, disco_bytes, " +
            "rede_bytes, gpu, disco_fila, disco_latencia_ms, espaco_livre_bytes) " +
            "VALUES ($t, $cpu, $ru, $rt, $es, $disco, $rede, $gpu, $fila, $lat, $livre);",
            ("$t", ms), ("$cpu", sistema.Cpu), ("$ru", sistema.RamUsada), ("$rt", sistema.RamTotal),
            ("$es", Inteiro(sistema.Es)), ("$disco", Inteiro(sistema.Disco)), ("$rede", Inteiro(sistema.Rede)),
            ("$gpu", sistema.Gpu), ("$fila", sistema.DiscoFila), ("$lat", sistema.DiscoLatenciaMs),
            ("$livre", sistema.EspacoLivre));

        var novos = new List<(string Chave, long Id)>();
        foreach (var a in aplicativos)
        {
            if (!_ids.TryGetValue(a.Chave, out var id))
            {
                id = (long)Consultar(conexao, transacao,
                    "INSERT INTO aplicativo (chave, nome, fabricante, pasta) VALUES ($c, $n, $f, $p) " +
                    "ON CONFLICT (chave) DO UPDATE SET nome = excluded.nome RETURNING id;",
                    ("$c", a.Chave), ("$n", a.Nome), ("$f", a.Fabricante), ("$p", a.Pasta))!;
                novos.Add((a.Chave, id));
            }

            Executar(conexao, transacao,
                "INSERT OR REPLACE INTO amostra_10s (instante, aplicativo_id, cpu, ram_privada, ram_conjunto, " +
                "es_bytes, disco_bytes, rede_bytes, gpu) VALUES ($t, $a, $cpu, $conf, $cj, $es, $disco, $rede, $gpu);",
                ("$t", ms), ("$a", id), ("$cpu", a.Cpu), ("$conf", a.Confirmada), ("$cj", a.ConjuntoPrivado),
                ("$es", Inteiro(a.Es)), ("$disco", Inteiro(a.Disco)), ("$rede", Inteiro(a.Rede)), ("$gpu", a.Gpu));
        }

        transacao.Commit();

        // Só depois do commit: um id de uma transação desfeita não pode ficar em cache.
        foreach (var (chave, id) in novos)
        {
            _ids[chave] = id;
        }
    }

    /// <summary>Resume os minutos e as horas já completos.</summary>
    public void Consolidar(DateTimeOffset agora)
    {
        var ms = agora.ToUnixTimeMilliseconds();
        using var conexao = banco.Abrir();
        using var transacao = conexao.BeginTransaction();

        var colunas = string.Join(", ", Metricas.Select(m => $"{m}_media, {m}_max, {m}_n"));
        var doBruto = string.Join(", ", Metricas.Select(m => $"avg({m}), max({m}), count({m})"));
        var doMinuto = string.Join(", ", Metricas.Select(m =>
            $"sum({m}_media * {m}_n) / nullif(sum({m}_n), 0), max({m}_max), sum({m}_n)"));

        Agregar(conexao, transacao, "agregado_1min", "amostra_10s", Minuto, ms, colunas, doBruto);
        Agregar(conexao, transacao, "agregado_1h", "agregado_1min", Hora, ms, colunas, doMinuto);
        transacao.Commit();
    }

    /// <summary>Apaga o que passou da retenção e, se o banco passar do teto, os dias mais antigos.</summary>
    public void Expurgar(DateTimeOffset agora, long tamanhoMaximo = TamanhoMaximo)
    {
        using var conexao = banco.Abrir();
        var ms = agora.ToUnixTimeMilliseconds();
        ApagarAntes(conexao, "amostra_10s", ms - (long)RetencaoBruta.TotalMilliseconds);
        ApagarAntes(conexao, "amostra_sistema", ms - (long)RetencaoPorMinuto.TotalMilliseconds);
        ApagarAntes(conexao, "agregado_1min", ms - (long)RetencaoPorMinuto.TotalMilliseconds);
        ApagarAntes(conexao, "agregado_1h", ms - (long)RetencaoPorHora.TotalMilliseconds);

        for (var dias = (int)RetencaoPorMinuto.TotalDays - 1; dias >= 1 && Ocupado(conexao) > tamanhoMaximo; dias--)
        {
            ApagarAntes(conexao, "agregado_1min", ms - dias * 24 * Hora);
            ApagarAntes(conexao, "amostra_sistema", ms - dias * 24 * Hora);
        }
    }

    public IReadOnlyList<PontoDeSistema> Sistema(DateTimeOffset desde)
    {
        using var conexao = banco.Abrir();
        using var comando = Comando(conexao, null,
            "SELECT (instante / 60000) * 60000 AS t, avg(cpu), avg(ram_usada) FROM amostra_sistema " +
            "WHERE instante >= $d GROUP BY t ORDER BY t;",
            ("$d", desde.ToUnixTimeMilliseconds()));
        using var leitor = comando.ExecuteReader();
        var pontos = new List<PontoDeSistema>();
        while (leitor.Read())
        {
            pontos.Add(new PontoDeSistema(
                DateTimeOffset.FromUnixTimeMilliseconds(leitor.GetInt64(0)), Numero(leitor, 1), Numero(leitor, 2)));
        }

        return pontos;
    }

    /// <summary>Até 24 h usa os resumos por minuto; acima disso, os por hora.</summary>
    public IReadOnlyList<AplicativoNoHistorico> Aplicativos(DateTimeOffset desde, DateTimeOffset agora)
    {
        var porHora = agora - desde > TimeSpan.FromHours(25);
        var tabela = porHora ? "agregado_1h" : "agregado_1min";
        var intervalo = porHora ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(1);

        using var conexao = banco.Abrir();
        var coletados = Convert.ToInt32(
            Consultar(conexao, null, $"SELECT count(DISTINCT instante) FROM {tabela} WHERE instante >= $d;",
                ("$d", desde.ToUnixTimeMilliseconds())),
            CultureInfo.InvariantCulture);

        using var comando = Comando(conexao, null,
            $"SELECT a.chave, a.nome, g.instante, g.cpu_media, g.cpu_max, g.ram_conjunto_media, " +
            $"g.ram_conjunto_max, g.ram_privada_media FROM {tabela} g JOIN aplicativo a ON a.id = g.aplicativo_id " +
            "WHERE g.instante >= $d ORDER BY g.aplicativo_id, g.instante;",
            ("$d", desde.ToUnixTimeMilliseconds()));
        using var leitor = comando.ExecuteReader();

        var porApp = new Dictionary<string, (string Nome, List<Ponto> Pontos)>(StringComparer.Ordinal);
        while (leitor.Read())
        {
            var chave = leitor.GetString(0);
            if (!porApp.TryGetValue(chave, out var app))
            {
                porApp[chave] = app = (leitor.GetString(1), []);
            }

            app.Pontos.Add(new Ponto(
                DateTimeOffset.FromUnixTimeMilliseconds(leitor.GetInt64(2)),
                Numero(leitor, 3), Numero(leitor, 4), Numero(leitor, 5), Numero(leitor, 6), Numero(leitor, 7)));
        }

        return porApp
            .Select(p => new AplicativoNoHistorico(
                p.Key, p.Value.Nome, Analise.Resumir(p.Value.Pontos, coletados, intervalo), p.Value.Pontos))
            .ToList();
    }

    private static void Agregar(
        SqliteConnection conexao, SqliteTransaction transacao, string destino, string origem,
        long balde, long agora, string colunas, string expressoes)
    {
        var ultimo = Consultar(conexao, transacao, $"SELECT max(instante) FROM {destino};");
        var de = ultimo is long u ? u + balde : 0;
        var ate = agora / balde * balde;
        Executar(conexao, transacao,
            $"INSERT OR REPLACE INTO {destino} (instante, aplicativo_id, {colunas}) " +
            $"SELECT (instante / {balde}) * {balde} AS t, aplicativo_id, {expressoes} FROM {origem} " +
            "WHERE instante >= $de AND instante < $ate GROUP BY t, aplicativo_id;",
            ("$de", de), ("$ate", ate));
    }

    private static void ApagarAntes(SqliteConnection conexao, string tabela, long limite) =>
        Executar(conexao, null, $"DELETE FROM {tabela} WHERE instante < $l;", ("$l", limite));

    private static long Ocupado(SqliteConnection conexao) =>
        ((long)Consultar(conexao, null, "PRAGMA page_count;")! - (long)Consultar(conexao, null, "PRAGMA freelist_count;")!)
        * (long)Consultar(conexao, null, "PRAGMA page_size;")!;

    private static long? Inteiro(double? valor) => valor is null ? null : (long)Math.Round(valor.Value);

    private static double? Numero(SqliteDataReader leitor, int coluna) =>
        leitor.IsDBNull(coluna) ? null : leitor.GetDouble(coluna);

    private static SqliteCommand Comando(
        SqliteConnection conexao, SqliteTransaction? transacao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = sql;
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
        }

        return comando;
    }

    private static void Executar(
        SqliteConnection conexao, SqliteTransaction? transacao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        using var comando = Comando(conexao, transacao, sql, parametros);
        comando.ExecuteNonQuery();
    }

    private static object? Consultar(
        SqliteConnection conexao, SqliteTransaction? transacao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        using var comando = Comando(conexao, transacao, sql, parametros);
        var valor = comando.ExecuteScalar();
        return valor is DBNull ? null : valor;
    }
}
