param([string]$Payload,[string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
[xml]$project=Get-Content -LiteralPath (Join-Path $root 'src/TORB/TORB.csproj')
$version=[string]$project.Project.PropertyGroup.Version
if(-not $Payload){$Payload=Join-Path $root 'artifacts\windows\payload'}
if(-not $Output){$Output=Join-Path $root ("artifacts\windows\TORB-"+$version+"-win-x64.msi")}
$Payload=[IO.Path]::GetFullPath($Payload)
$Output=[IO.Path]::GetFullPath($Output)
if(-not $Payload.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) -or -not $Output.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Build paths must remain within TORB workspace'}
& (Join-Path $PSScriptRoot 'Validate-Payload.ps1') -Payload $Payload -Version $version
$wix=Join-Path $root 'BuildTools\wix\wix.exe'
if(-not(Test-Path -LiteralPath $wix)){dotnet tool install wix --tool-path (Join-Path $root 'BuildTools\wix') --version 4.0.6;if($LASTEXITCODE){throw 'WiX installation failed'}}
& (Join-Path $PSScriptRoot 'Build-CloseHelper.ps1')
$script=Join-Path $PSScriptRoot 'Generate-Wix.py'
& python $script $Payload $PSScriptRoot
if($LASTEXITCODE){throw 'WiX source generation failed'}
& $wix build (Join-Path $PSScriptRoot 'TORB.generated.wxs') -arch x64 -dcl low -cc (Join-Path $root "BuildTools/cab-cache") -o $Output
if($LASTEXITCODE){throw 'Installer build failed'}
Get-FileHash -LiteralPath $Output -Algorithm SHA256
