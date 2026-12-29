using System.Text;

namespace PainelPC.Data;

/// <summary>
/// Cada item leva o banco para a versão seguinte. Nunca altere um item já publicado: acrescente outro.
/// Datas são milissegundos Unix (UTC). Métrica sem medição é NULL, nunca zero.
/// </summary>
internal static class Migracoes
{
    public static IReadOnlyList<string> Todas { get; } = [Versao1()];

    private static string Versao1()
    {
        var sql = new StringBuilder("""
            CREATE TABLE aplicativo (
                id INTEGER PRIMARY KEY,
                chave TEXT NOT NULL UNIQUE,
                nome TEXT NOT NULL,
                fabricante TEXT,
                pasta TEXT
            );
            CREATE TABLE executavel (
                id INTEGER PRIMARY KEY,
                aplicativo_id INTEGER NOT NULL REFERENCES aplicativo(id),
                caminho TEXT NOT NULL,
                tamanho INTEGER,
                modificado_em INTEGER,
                hash_sha256 TEXT,
                assinatura_estado TEXT,
                assinante TEXT,
                versao TEXT,
                UNIQUE (caminho, tamanho, modificado_em)
            );
            CREATE TABLE sessao_processo (
                id INTEGER PRIMARY KEY,
                executavel_id INTEGER REFERENCES executavel(id),
                pid INTEGER NOT NULL,
                criado_em INTEGER NOT NULL,
                encerrado_em INTEGER,
                pai_id INTEGER REFERENCES sessao_processo(id),
                linha_comando_mascarada TEXT,
                UNIQUE (pid, criado_em)
            );
            CREATE TABLE item_inicializacao (
                id INTEGER PRIMARY KEY,
                tipo TEXT NOT NULL CHECK (tipo IN ('registro', 'pasta', 'tarefa', 'servico')),
                local TEXT NOT NULL,
                nome TEXT NOT NULL,
                alvo TEXT,
                habilitado INTEGER,
                visto_em INTEGER NOT NULL,
                UNIQUE (tipo, local, nome)
            );
            CREATE TABLE servico (
                nome TEXT PRIMARY KEY,
                exibicao TEXT,
                tipo_inicio TEXT,
                estado TEXT,
                conta TEXT,
                pid INTEGER,
                dependencias TEXT
            );
            CREATE TABLE amostra_10s (
                instante INTEGER NOT NULL,
                aplicativo_id INTEGER NOT NULL REFERENCES aplicativo(id),
                cpu REAL,
                ram_privada INTEGER,
                ram_conjunto INTEGER,
                es_bytes INTEGER,
                disco_bytes INTEGER,
                rede_bytes INTEGER,
                gpu REAL,
                PRIMARY KEY (instante, aplicativo_id)
            ) WITHOUT ROWID;
            CREATE TABLE amostra_sistema (
                instante INTEGER PRIMARY KEY,
                cpu REAL,
                ram_usada INTEGER,
                ram_total INTEGER,
                es_bytes INTEGER,
                disco_bytes INTEGER,
                rede_bytes INTEGER,
                gpu REAL,
                disco_fila REAL,
                disco_latencia_ms REAL,
                paginas_lidas_s REAL,
                dpc_pct REAL,
                temperatura_c REAL,
                espaco_livre_bytes INTEGER
            );
            CREATE TABLE classificacao (
                id INTEGER PRIMARY KEY,
                item_tipo TEXT NOT NULL,
                item_chave TEXT NOT NULL,
                categoria TEXT NOT NULL,
                recomendacao TEXT NOT NULL,
                motivo TEXT NOT NULL,
                efeito_fechar TEXT NOT NULL,
                confianca TEXT NOT NULL,
                regra_id TEXT,
                sinais_suspeita TEXT,
                UNIQUE (item_tipo, item_chave)
            );
            CREATE TABLE regra_usuario (
                id INTEGER PRIMARY KEY,
                criterios_json TEXT NOT NULL,
                categoria TEXT,
                recomendacao TEXT,
                descricao TEXT,
                ativa INTEGER NOT NULL DEFAULT 1
            );
            CREATE TABLE ignorado (
                id INTEGER PRIMARY KEY,
                criterios_json TEXT NOT NULL,
                motivo TEXT,
                criado_em INTEGER NOT NULL
            );
            CREATE TABLE calculo_nota (
                id INTEGER PRIMARY KEY,
                instante INTEGER NOT NULL,
                area TEXT NOT NULL,
                valor REAL CHECK (valor IS NULL OR valor BETWEEN 0 AND 100),
                versao_formula INTEGER NOT NULL,
                janela_inicio INTEGER NOT NULL,
                janela_fim INTEGER NOT NULL,
                detalhes_json TEXT NOT NULL
            );
            CREATE TABLE plano (
                id INTEGER PRIMARY KEY,
                criado_em INTEGER NOT NULL,
                simulado INTEGER NOT NULL
            );
            CREATE TABLE acao (
                id INTEGER PRIMARY KEY,
                plano_id INTEGER NOT NULL REFERENCES plano(id),
                tipo TEXT NOT NULL,
                alvo TEXT NOT NULL,
                estado_anterior_json TEXT,
                estado_novo_json TEXT,
                risco TEXT NOT NULL,
                aprovado INTEGER NOT NULL DEFAULT 0,
                simulado INTEGER NOT NULL,
                resultado TEXT,
                ponto_restauracao TEXT,
                desfeito_em INTEGER
            );
            CREATE TABLE log (
                id INTEGER PRIMARY KEY,
                instante INTEGER NOT NULL,
                nivel TEXT NOT NULL,
                evento TEXT NOT NULL,
                acao_id INTEGER REFERENCES acao(id)
            );
            CREATE INDEX ix_amostra_10s_app ON amostra_10s (aplicativo_id, instante);

            """);

        string[] metricas = ["cpu", "ram_privada", "ram_conjunto", "es_bytes", "disco_bytes", "rede_bytes", "gpu"];
        foreach (var tabela in new[] { "agregado_1min", "agregado_1h" })
        {
            sql.Append($"CREATE TABLE {tabela} (instante INTEGER NOT NULL, ")
               .Append("aplicativo_id INTEGER NOT NULL REFERENCES aplicativo(id), ");
            foreach (var metrica in metricas)
            {
                sql.Append($"{metrica}_media REAL, {metrica}_max REAL, {metrica}_n INTEGER NOT NULL DEFAULT 0, ");
            }

            sql.AppendLine("PRIMARY KEY (instante, aplicativo_id)) WITHOUT ROWID;")
               .AppendLine($"CREATE INDEX ix_{tabela}_app ON {tabela} (aplicativo_id, instante);");
        }

        return sql.ToString();
    }
}
