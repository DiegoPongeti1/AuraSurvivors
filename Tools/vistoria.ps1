# Fotografa o jogo ou mede o equilíbrio com um robô, sem abrir janela (Unity em modo batch).
#   ./Tools/vistoria.ps1 fotos            -> imagens em Logs\vistoria
#   ./Tools/vistoria.ps1 equilibrio       -> Logs\vistoria\equilibrio.txt
#   ./Tools/vistoria.ps1 cartoes          -> refaz as fotos dos mapas usadas no menu
# -Filtro: nas fotos, as cenas que contêm o texto; no equilíbrio, personagens, mapa (fogo, neve) e
# modo (0, 1, 2), por exemplo "Kael,neve,2". -Segundos é o tempo real máximo de cada partida.
param([ValidateSet('fotos', 'equilibrio', 'cartoes')][string]$Modo = 'fotos', [string]$Filtro = '', [string]$Pasta = '', [int]$Segundos = 60)

$unity = 'F:\Ferramentas\Unity\6000.3.30f1\Editor\Unity.exe'
$projeto = Split-Path -Parent $PSScriptRoot
if (-not $Pasta) { $Pasta = Join-Path $projeto 'Logs\vistoria' }
New-Item -ItemType Directory -Force $Pasta | Out-Null

$argumentos = @('-batchmode', '-projectPath', "`"$projeto`"",
    '-executeMethod', 'AuraSurvivors.EditorTools.Vistoria.Run',
    '-logFile', "`"$(Join-Path $Pasta 'vistoria.log')`"", '-vistoria', $Modo, '-pasta', "`"$Pasta`"")
$argumentos += @('-segundos', $Segundos)
if ($Filtro) { $argumentos += @('-filtro', "`"$Filtro`"") }
if ($Modo -eq 'equilibrio') { $argumentos += '-nographics' }
$processo = Start-Process $unity -ArgumentList $argumentos -PassThru
$processo.WaitForExit()
Write-Output "vistoria $Modo -> codigo $($processo.ExitCode)"
exit $processo.ExitCode
