$ErrorActionPreference = 'Stop'
$launcher = Join-Path (Split-Path $PSScriptRoot -Parent) 'IconTools\Start-IndependentApplication.ps1'
if (-not (Test-Path -LiteralPath $launcher)) { $launcher = Join-Path $PSScriptRoot 'Shared\Start-IndependentApplication.ps1' }
$executable = Join-Path $PSScriptRoot 'publish\TORB.exe'
& $launcher -ExecutablePath $executable
