# Roda um método do Editor sem abrir janela e mostra só os erros.
#   ./Tools/unity.ps1 AuraSurvivors.EditorTools.EnemyBuilder.Refresh
param([Parameter(Mandatory)][string]$Metodo, [string]$Log = '')

$unity = 'F:\Ferramentas\Unity\6000.3.30f1\Editor\Unity.exe'
$projeto = Split-Path -Parent $PSScriptRoot
if (-not $Log) { $Log = Join-Path $projeto 'Logs\unity.log' }
$processo = Start-Process $unity -PassThru -ArgumentList @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$projeto`"",
    '-executeMethod', $Metodo, '-logFile', "`"$Log`"")
$processo.WaitForExit()
Select-String -Path $Log -Pattern 'error CS\d+|Shader error|Exception:|^INIMIGOS|^CONFIGURACAO' |
    ForEach-Object { $_.Line } | Select-Object -Unique -First 40
Write-Output "$Metodo -> codigo $($processo.ExitCode)"
exit $processo.ExitCode
