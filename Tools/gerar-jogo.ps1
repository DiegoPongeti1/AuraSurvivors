# Gera o executável em Build\AuraSurvivors.exe. Feche o jogo antes de rodar.
# Use -Configurar na primeira vez ou depois de mudar as configurações do projeto.
param([switch]$Configurar)

$unity = 'F:\Ferramentas\Unity\6000.3.30f1\Editor\Unity.exe'
$projeto = Split-Path -Parent $PSScriptRoot
New-Item -ItemType Directory -Force (Join-Path $projeto 'Logs') | Out-Null

$exe = Join-Path $projeto 'Build\AuraSurvivors.exe'
if (Get-Process AuraSurvivors -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
    Write-Output 'O jogo está aberto. Feche-o e rode de novo.'
    exit 2
}

function Invoke-Unity([string]$metodo, [string]$log) {
    $argumentos = @('-batchmode', '-quit', '-projectPath', "`"$projeto`"",
        '-executeMethod', $metodo, '-logFile', "`"$(Join-Path $projeto "Logs\$log")`"")
    $processo = Start-Process $unity -ArgumentList $argumentos -PassThru
    $processo.WaitForExit()
    Write-Output "$metodo -> codigo $($processo.ExitCode)"
    if ($processo.ExitCode -ne 0) { exit $processo.ExitCode }
}

if ($Configurar) { Invoke-Unity 'AuraSurvivors.EditorTools.ProjectSetup.Configure' 'configurar.log' }
Invoke-Unity 'AuraSurvivors.EditorTools.BuildGame.BuildWindows' 'build.log'
