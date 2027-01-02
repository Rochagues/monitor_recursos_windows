<#
Mede o consumo do PainelPC de fora dele, somando o aplicativo e o coletor elevado.
CPU: percentual da máquina inteira, como no Gerenciador de Tarefas (aba Detalhes).
Memória: conjunto de trabalho privado, a coluna "Memória" do Gerenciador de Tarefas.
#>
param(
    [int]$Segundos = 300,
    [string]$Rotulo = "medição"
)
$ErrorActionPreference = 'Stop'

function Ler {
    Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "Name LIKE 'PainelPC%'"
}

$nucleos = [Environment]::ProcessorCount
$memorias = @()
$inicio = Ler
if (-not $inicio) { throw 'O PainelPC não está aberto.' }
$relogio = [Diagnostics.Stopwatch]::StartNew()
while ($relogio.Elapsed.TotalSeconds -lt $Segundos) {
    Start-Sleep -Seconds 5
    $agora = Ler
    if (-not $agora) { throw 'O PainelPC foi fechado durante a medição.' }
    $memorias += ($agora | Measure-Object WorkingSetPrivate -Sum).Sum
}
$decorrido = $relogio.Elapsed.TotalSeconds

$cpu = 0
foreach ($p in $agora) {
    $antes = $inicio | Where-Object IDProcess -eq $p.IDProcess
    if ($antes) { $cpu += $p.PercentProcessorTime - $antes.PercentProcessorTime }
}
$cpuMedia = $cpu / 1e7 / $decorrido / $nucleos * 100
$mem = $memorias | Measure-Object -Average -Maximum

'MEDIÇÃO [{0}] {1:N0} s, {2} processadores lógicos: CPU média {3:N2}% | memória privada média {4:N1} MB, máxima {5:N1} MB' -f `
    $Rotulo, $decorrido, $nucleos, $cpuMedia, ($mem.Average / 1MB), ($mem.Maximum / 1MB)
