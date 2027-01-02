using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using PainelPC.Core.Monitoramento;

namespace PainelPC.Windows;

/// <summary>
/// Inicia o coletor elevado (o Windows pede confirmação) e recebe disco e rede por processo.
/// Os dados só vão do coletor para o aplicativo; o aplicativo não envia comandos.
/// </summary>
public sealed class ColetaDetalhada : IAsyncDisposable
{
    private readonly AcumuladorDetalhado _acumulador = new();
    private NamedPipeServerStream? _canal;
    private Task? _leitura;
    private volatile bool _ativa;

    public bool Ativa => _ativa;

    /// <summary>Identificador do processo coletor, para medir o consumo do próprio PainelPC.</summary>
    public int? PidDoColetor { get; private set; }

    public string? Erro { get; private set; }

    public IReadOnlyDictionary<int, (long Disco, long Rede)>? Retirar() => _ativa ? _acumulador.Retirar() : null;

    public async Task IniciarAsync(string executavel, TimeSpan espera)
    {
        if (_ativa)
        {
            return;
        }

        if (!File.Exists(executavel))
        {
            throw new FileNotFoundException("O coletor elevado não foi encontrado ao lado do PainelPC.", executavel);
        }

        await EncerrarCanalAsync();
        Erro = null;
        var nome = "PainelPC-" + Guid.NewGuid().ToString("N");
        var acesso = new PipeSecurity();
        acesso.AddAccessRule(new PipeAccessRule(
            WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        // Se a elevação usar outra conta de administrador, ela também precisa conectar.
        acesso.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        _canal = NamedPipeServerStreamAcl.Create(
            nome, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, acesso);

        var inicio = new ProcessStartInfo(executavel)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        inicio.ArgumentList.Add("--coleta");
        inicio.ArgumentList.Add(nome);
        inicio.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        Process processo;
        try
        {
            processo = Process.Start(inicio) ?? throw new InvalidOperationException("O coletor não iniciou.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            await EncerrarCanalAsync();
            throw new OperationCanceledException("A elevação foi cancelada.", e);
        }

        using (processo)
        {
            using var limite = new CancellationTokenSource(espera);
            try
            {
                await _canal.WaitForConnectionAsync(limite.Token);
            }
            catch (OperationCanceledException e)
            {
                await EncerrarCanalAsync();
                throw new TimeoutException("O coletor elevado não respondeu.", e);
            }

            // Só aceita dados do processo que este aplicativo iniciou.
            if (!GetNamedPipeClientProcessId(_canal.SafePipeHandle, out var cliente) || cliente != processo.Id)
            {
                await EncerrarCanalAsync();
                throw new InvalidOperationException("Outro programa tentou se passar pelo coletor.");
            }

            PidDoColetor = processo.Id;
        }

        _ativa = true;
        _leitura = LerAsync(_canal);
    }

    private async Task LerAsync(NamedPipeServerStream canal)
    {
        try
        {
            using var leitor = new StreamReader(canal, leaveOpen: true);
            while (await leitor.ReadLineAsync() is { } linha)
            {
                var pacote = JsonSerializer.Deserialize<PacoteDetalhado>(linha);
                if (pacote?.Erro is { } erro)
                {
                    Erro = erro;
                    break;
                }

                if (pacote is not null)
                {
                    _acumulador.Somar(pacote);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or JsonException or OperationCanceledException)
        {
            Erro = e.Message;
        }
        finally
        {
            _ativa = false;
            PidDoColetor = null;
        }
    }

    private async Task EncerrarCanalAsync()
    {
        _ativa = false;
        if (_canal is { } canal)
        {
            _canal = null;
            await canal.DisposeAsync(); // o coletor percebe o canal fechado e encerra sozinho
        }

        if (_leitura is { } leitura)
        {
            _leitura = null;
            await leitura.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public async ValueTask DisposeAsync() => await EncerrarCanalAsync();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle canal, out int pid);
}
