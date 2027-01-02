using System.Runtime.InteropServices;
using System.Text;
using PainelPC.Core.Monitoramento;
using PainelPC.Windows.Nativo;

namespace PainelPC.Windows.Coleta;

/// <summary>
/// Confere a assinatura sem acessar a rede: a revogação do certificado não é consultada.
/// </summary>
public static class VerificadorDeAssinatura
{
    public static Assinatura Verificar(string caminho)
    {
        try
        {
            // Abre antes, para distinguir "sem acesso" de "sem assinatura".
            using var arquivo = File.Open(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var (resultado, assinante) = VerificarIncorporada(caminho);
            if (resultado == 0)
            {
                return new Assinatura(EstadoAssinatura.Valida, assinante);
            }

            if (resultado is Confianca.SemAssinatura or Confianca.FormatoDesconhecido or Confianca.ProvedorDesconhecido)
            {
                return VerificarPorCatalogo(caminho, arquivo, "SHA256")
                    ?? VerificarPorCatalogo(caminho, arquivo, "SHA1")
                    ?? new Assinatura(EstadoAssinatura.SemAssinatura);
            }

            return new Assinatura(EstadoAssinatura.Invalida, assinante);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Assinatura.NaoDisponivel;
        }
    }

    private static (int Resultado, string? Assinante) VerificarIncorporada(string caminho)
    {
        var info = new Confianca.InfoArquivo
        {
            cbStruct = (uint)Marshal.SizeOf<Confianca.InfoArquivo>(),
            pcwszFilePath = caminho,
        };
        return Chamar(Confianca.EscolhaArquivo, info);
    }

    private static Assinatura? VerificarPorCatalogo(string caminho, FileStream arquivo, string algoritmo)
    {
        if (!Confianca.CryptCATAdminAcquireContext2(out var admin, IntPtr.Zero, algoritmo, IntPtr.Zero, 0))
        {
            return null;
        }

        try
        {
            arquivo.Position = 0;
            var tamanho = 0;
            Confianca.CryptCATAdminCalcHashFromFileHandle2(admin, arquivo.SafeFileHandle, ref tamanho, null, 0);
            if (tamanho <= 0)
            {
                return null;
            }

            var hash = new byte[tamanho];
            if (!Confianca.CryptCATAdminCalcHashFromFileHandle2(admin, arquivo.SafeFileHandle, ref tamanho, hash, 0))
            {
                return null;
            }

            var contexto = Confianca.CryptCATAdminEnumCatalogFromHash(admin, hash, tamanho, 0, IntPtr.Zero);
            if (contexto == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var catalogo = new Confianca.CatalogInfo { cbStruct = (uint)Marshal.SizeOf<Confianca.CatalogInfo>() };
                if (!Confianca.CryptCATCatalogInfoFromContext(contexto, ref catalogo, 0))
                {
                    return null;
                }

                var memoria = GCHandle.Alloc(hash, GCHandleType.Pinned);
                try
                {
                    var info = new Confianca.InfoCatalogo
                    {
                        cbStruct = (uint)Marshal.SizeOf<Confianca.InfoCatalogo>(),
                        pcwszCatalogFilePath = catalogo.wszCatalogFile,
                        pcwszMemberTag = Convert.ToHexString(hash),
                        pcwszMemberFilePath = caminho,
                        pbCalculatedFileHash = memoria.AddrOfPinnedObject(),
                        cbCalculatedFileHash = (uint)tamanho,
                        hCatAdmin = admin,
                    };
                    var (resultado, assinante) = Chamar(Confianca.EscolhaCatalogo, info);
                    return new Assinatura(
                        resultado == 0 ? EstadoAssinatura.Valida : EstadoAssinatura.Invalida, assinante, PorCatalogo: true);
                }
                finally
                {
                    memoria.Free();
                }
            }
            finally
            {
                Confianca.CryptCATAdminReleaseCatalogContext(admin, contexto, 0);
            }
        }
        finally
        {
            Confianca.CryptCATAdminReleaseContext(admin, 0);
        }
    }

    private static (int, string?) Chamar<T>(uint escolha, T info)
        where T : struct
    {
        var ponteiro = Marshal.AllocHGlobal(Marshal.SizeOf<T>());
        Marshal.StructureToPtr(info, ponteiro, false);
        var acao = Confianca.VerificacaoGenerica;
        var dados = new Confianca.Dados
        {
            cbStruct = (uint)Marshal.SizeOf<Confianca.Dados>(),
            dwUIChoice = Confianca.UiNenhuma,
            dwUnionChoice = escolha,
            pUnion = ponteiro,
            dwStateAction = Confianca.AcaoVerificar,
            dwProvFlags = Confianca.SemRevogacao | Confianca.SomenteCacheLocal,
        };

        try
        {
            var resultado = Confianca.WinVerifyTrust(-1, ref acao, ref dados);
            return (resultado, Assinante(dados.hWVTStateData));
        }
        finally
        {
            dados.dwStateAction = Confianca.AcaoFechar;
            _ = Confianca.WinVerifyTrust(-1, ref acao, ref dados);
            Marshal.DestroyStructure<T>(ponteiro);
            Marshal.FreeHGlobal(ponteiro);
        }
    }

    private static string? Assinante(IntPtr estado)
    {
        if (estado == IntPtr.Zero)
        {
            return null;
        }

        var provedor = Confianca.WTHelperProvDataFromStateData(estado);
        if (provedor == IntPtr.Zero)
        {
            return null;
        }

        var assinante = Confianca.WTHelperGetProvSignerFromChain(provedor, 0, false, 0);
        if (assinante == IntPtr.Zero || Marshal.ReadInt32(assinante, 12) == 0) // csCertChain
        {
            return null;
        }

        var cadeia = Marshal.ReadIntPtr(assinante, 16); // pasCertChain
        var certificado = Marshal.ReadIntPtr(cadeia, 8); // CRYPT_PROVIDER_CERT.pCert
        var nome = new StringBuilder(256);
        return Confianca.CertGetNameStringW(certificado, 4, 0, IntPtr.Zero, nome, nome.Capacity) > 1
            ? nome.ToString()
            : null;
    }
}
