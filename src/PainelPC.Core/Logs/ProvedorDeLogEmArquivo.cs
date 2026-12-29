using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace PainelPC.Core.Logs;

/// <summary>
/// Grava o log em um arquivo por dia, divide por tamanho e apaga os antigos.
/// Uma falha ao gravar nunca derruba o aplicativo.
/// </summary>
public sealed class ProvedorDeLogEmArquivo : ILoggerProvider
{
    private const string Prefixo = "painelpc-";

    private readonly string _pasta;
    private readonly TimeProvider _relogio;
    private readonly LogLevel _nivelMinimo;
    private readonly long _tamanhoMaximo;
    private readonly int _diasMantidos;
    private readonly Lock _trava = new();
    private DateOnly? _ultimaLimpeza;

    public ProvedorDeLogEmArquivo(
        string pasta,
        LogLevel nivelMinimo = LogLevel.Information,
        TimeProvider? relogio = null,
        long tamanhoMaximo = 5 * 1024 * 1024,
        int diasMantidos = 14)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pasta);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tamanhoMaximo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(diasMantidos);
        _pasta = pasta;
        _nivelMinimo = nivelMinimo;
        _relogio = relogio ?? TimeProvider.System;
        _tamanhoMaximo = tamanhoMaximo;
        _diasMantidos = diasMantidos;
    }

    public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

    public void Dispose()
    {
        // Cada escrita abre e fecha o arquivo: não há nada a liberar.
    }

    private void Gravar(LogLevel nivel, string categoria, string mensagem, Exception? excecao)
    {
        var agora = _relogio.GetLocalNow();
        var texto = new StringBuilder()
            .Append(agora.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
            .Append(" [").Append(Sigla(nivel)).Append("] ")
            .Append(categoria).Append(": ")
            // Uma mensagem com quebra de linha não pode forjar outra entrada no log.
            .Append(mensagem.ReplaceLineEndings(" | "))
            .AppendLine();

        if (excecao is not null)
        {
            foreach (var linha in excecao.ToString().ReplaceLineEndings("\n").Split('\n'))
            {
                texto.Append("    ").AppendLine(linha);
            }
        }

        lock (_trava)
        {
            try
            {
                Directory.CreateDirectory(_pasta);
                var hoje = DateOnly.FromDateTime(agora.DateTime);
                if (_ultimaLimpeza != hoje)
                {
                    ApagarAntigos(hoje);
                    _ultimaLimpeza = hoje;
                }

                File.AppendAllText(ArquivoAtual(hoje), texto.ToString(), Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"Falha ao gravar o log: {e.Message}");
            }
        }
    }

    private string ArquivoAtual(DateOnly dia)
    {
        var data = dia.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        for (var parte = 0; ; parte++)
        {
            var sufixo = parte == 0 ? string.Empty : "." + parte.ToString(CultureInfo.InvariantCulture);
            var arquivo = new FileInfo(Path.Combine(_pasta, $"{Prefixo}{data}{sufixo}.log"));
            if (!arquivo.Exists || arquivo.Length < _tamanhoMaximo)
            {
                return arquivo.FullName;
            }
        }
    }

    private void ApagarAntigos(DateOnly hoje)
    {
        var limite = hoje.AddDays(-_diasMantidos);
        foreach (var arquivo in Directory.EnumerateFiles(_pasta, Prefixo + "*.log"))
        {
            var nome = Path.GetFileName(arquivo);
            if (nome.Length >= Prefixo.Length + 8
                && DateOnly.TryParseExact(
                    nome.AsSpan(Prefixo.Length, 8), "yyyyMMdd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                && data <= limite)
            {
                File.Delete(arquivo);
            }
        }
    }

    private static string Sigla(LogLevel nivel) => nivel switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "AVI",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRI",
        _ => "---",
    };

    private sealed class Registrador(ProvedorDeLogEmArquivo provedor, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None && logLevel >= provedor._nivelMinimo;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provedor.Gravar(logLevel, categoria, formatter(state, exception), exception);
            }
        }
    }
}
