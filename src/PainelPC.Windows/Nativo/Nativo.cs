using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PainelPC.Windows.Nativo;

/// <summary>Somente funções de leitura. Nada aqui encerra ou altera processos, serviços ou arquivos.</summary>
internal static class Api
{
    public const int SystemProcessInformation = 5;
    public const int SystemProcessIdInformation = 88;
    public const uint StatusInfoLengthMismatch = 0xC0000004;
    public const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("ntdll.dll")]
    public static extern uint NtQuerySystemInformation(int classe, IntPtr buffer, int tamanho, out int necessario);

    [StructLayout(LayoutKind.Sequential)]
    public struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessIdInformation
    {
        public IntPtr ProcessId;
        public UnicodeString ImageName;
    }

    [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")]
    public static extern uint NtQueryProcessImage(int classe, ref ProcessIdInformation info, int tamanho, IntPtr necessario);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern SafeProcessHandle OpenProcess(uint acesso, bool herdar, int pid);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool QueryFullProcessImageNameW(SafeProcessHandle processo, uint opcoes, StringBuilder nome, ref int tamanho);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern uint QueryDosDeviceW(string dispositivo, StringBuilder destino, int maximo);

    [DllImport("kernel32.dll")]
    public static extern bool GetSystemTimes(out long ocioso, out long nucleo, out long usuario);

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    public static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    [DllImport("iphlpapi.dll")]
    public static extern uint GetIfTable2(out IntPtr tabela);

    [DllImport("iphlpapi.dll")]
    public static extern void FreeMibTable(IntPtr tabela);

    public delegate bool EnumWindowsProc(IntPtr janela, IntPtr parametro);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc retorno, IntPtr parametro);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr janela);

    [DllImport("user32.dll")]
    public static extern int GetWindowTextLengthW(IntPtr janela);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr janela, out int pid);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int SHLoadIndirectString(string origem, StringBuilder destino, int tamanho, IntPtr reservado);

    // ---- Serviços ----
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr OpenSCManagerW(string? maquina, string? banco, uint acesso);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool EnumServicesStatusExW(
        IntPtr gerenciador, int nivel, uint tipo, uint estado, IntPtr buffer, int tamanho,
        out int necessario, out int retornados, ref int retomar, string? grupo);

    [DllImport("advapi32.dll")]
    public static extern bool CloseServiceHandle(IntPtr handle);

    // ---- Contadores de desempenho (PDH) ----
    public const uint PdhFmtDouble = 0x00000200;
    public const uint PdhFmtNoCap100 = 0x00008000;
    public const uint PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    public struct PdhValue
    {
        public uint Status;
        public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PdhItem
    {
        public IntPtr Name;
        public PdhValue Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhOpenQueryW(string? origem, IntPtr dados, out IntPtr consulta);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhAddEnglishCounterW(IntPtr consulta, string caminho, IntPtr dados, out IntPtr contador);

    [DllImport("pdh.dll")]
    public static extern uint PdhCollectQueryData(IntPtr consulta);

    [DllImport("pdh.dll")]
    public static extern uint PdhGetFormattedCounterValue(IntPtr contador, uint formato, out uint tipo, out PdhValue valor);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhGetFormattedCounterArrayW(
        IntPtr contador, uint formato, ref int tamanho, out int itens, IntPtr buffer);

    [DllImport("pdh.dll")]
    public static extern uint PdhCloseQuery(IntPtr consulta);
}

/// <summary>Verificação de assinatura Authenticode (incorporada ou por catálogo).</summary>
internal static class Confianca
{
    public static readonly Guid VerificacaoGenerica = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public const uint UiNenhuma = 2;
    public const uint EscolhaArquivo = 1;
    public const uint EscolhaCatalogo = 2;
    public const uint AcaoVerificar = 1;
    public const uint AcaoFechar = 2;
    public const uint SemRevogacao = 0x10;
    public const uint SomenteCacheLocal = 0x1000; // nunca acessa a rede
    public const int SemAssinatura = unchecked((int)0x800B0100);
    public const int FormatoDesconhecido = unchecked((int)0x800B0003);
    public const int ProvedorDesconhecido = unchecked((int)0x800B0001);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct InfoArquivo
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct InfoCatalogo
    {
        public uint cbStruct;
        public uint dwCatalogVersion;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszCatalogFilePath;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszMemberTag;
        [MarshalAs(UnmanagedType.LPWStr)] public string pcwszMemberFilePath;
        public IntPtr hMemberFile;
        public IntPtr pbCalculatedFileHash;
        public uint cbCalculatedFileHash;
        public IntPtr pcCatalogContext;
        public IntPtr hCatAdmin;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Dados
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pUnion;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct CatalogInfo
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string wszCatalogFile;
    }

    [DllImport("wintrust.dll")]
    public static extern int WinVerifyTrust(IntPtr janela, ref Guid acao, ref Dados dados);

    [DllImport("wintrust.dll")]
    public static extern IntPtr WTHelperProvDataFromStateData(IntPtr estado);

    [DllImport("wintrust.dll")]
    public static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr dados, uint assinante, bool contra, uint indiceContra);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode)]
    public static extern int CertGetNameStringW(IntPtr certificado, uint tipo, uint opcoes, IntPtr parametro, StringBuilder nome, int tamanho);

    [DllImport("wintrust.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool CryptCATAdminAcquireContext2(out IntPtr admin, IntPtr subsistema, string algoritmo, IntPtr politica, uint opcoes);

    [DllImport("wintrust.dll", SetLastError = true)]
    public static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, SafeFileHandle arquivo, ref int tamanho, byte[]? hash, uint opcoes);

    [DllImport("wintrust.dll", SetLastError = true)]
    public static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte[] hash, int tamanho, uint opcoes, IntPtr anterior);

    [DllImport("wintrust.dll", SetLastError = true)]
    public static extern bool CryptCATCatalogInfoFromContext(IntPtr contexto, ref CatalogInfo info, uint opcoes);

    [DllImport("wintrust.dll")]
    public static extern bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr contexto, uint opcoes);

    [DllImport("wintrust.dll")]
    public static extern bool CryptCATAdminReleaseContext(IntPtr admin, uint opcoes);
}
