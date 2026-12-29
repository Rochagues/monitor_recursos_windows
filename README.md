# PainelPC

Monitor de recursos para Windows 10/11 (64 bits). Requisitos em [docs/ESPECIFICACAO.md](docs/ESPECIFICACAO.md) e plano em [docs/PLANO.md](docs/PLANO.md).

**Situação:** esqueleto da fase (a). Há navegação, log e banco de dados. Ainda não há monitoramento.

## Abrir sem instalar nada

1. No GitHub, abra **Actions**, escolha a execução mais recente e verde de **CI**.
2. Em **Artifacts**, baixe `PainelPC-win-x64`.
3. Extraia o ZIP em uma pasta e execute `PainelPC.exe`.

O executável não é assinado. Se o Windows mostrar o SmartScreen, use **Mais informações > Executar assim mesmo**.

## Compilar na sua máquina

Requer o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) x64. Na pasta do projeto:

```powershell
dotnet build PainelPC.slnx -c Release
```

```powershell
dotnet test PainelPC.slnx -c Release
```

```powershell
dotnet run --project src/PainelPC.App -c Release
```

## Onde ficam os dados

`%LOCALAPPDATA%\PainelPC`: banco `painelpc.db` e pasta `logs` (arquivos com mais de 14 dias são apagados).
