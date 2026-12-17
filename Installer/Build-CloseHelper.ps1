param()
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if(-not(Test-Path -LiteralPath $locator)){throw 'Visual Studio Build Tools with C++ support is required'}
$vs=& $locator -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'MSVC x64 build tools were not found'}
$vc=Get-ChildItem -LiteralPath (Join-Path $vs 'VC\Tools\MSVC') -Directory | Sort-Object Name -Descending | Where-Object {Test-Path -LiteralPath (Join-Path $_.FullName 'bin\Hostx64\x64\cl.exe')} | Select-Object -First 1
$kits=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
$sdk=Get-ChildItem -LiteralPath (Join-Path $kits 'Include') -Directory | Sort-Object Name -Descending | Where-Object {Test-Path -LiteralPath (Join-Path $_.FullName 'um\Msi.h')} | Select-Object -First 1
if(-not $vc -or -not $sdk){throw 'MSVC and Windows SDK headers are required'}
$output=Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$original=@{PATH=$env:PATH;INCLUDE=$env:INCLUDE;LIB=$env:LIB}
try {
    $env:PATH=(Join-Path $vc.FullName 'bin\Hostx64\x64')+';'+$env:PATH
    $env:INCLUDE=((Join-Path $vc.FullName 'include'),(Join-Path $sdk.FullName 'um'),(Join-Path $sdk.FullName 'shared'),(Join-Path $sdk.FullName 'ucrt')) -join ';'
    $env:LIB=((Join-Path $vc.FullName 'lib\x64'),(Join-Path $kits ('Lib\'+$sdk.Name+'\um\x64')),(Join-Path $kits ('Lib\'+$sdk.Name+'\ucrt\x64'))) -join ';'
    & (Join-Path $vc.FullName 'bin\Hostx64\x64\cl.exe') /nologo /LD /MT /std:c++17 /O2 /EHsc /utf-8 /W4 /WX /Brepro ('/Fo'+(Join-Path $output 'CloseTorb.obj')) ('/Fe'+(Join-Path $output 'CloseTorb.dll')) (Join-Path $PSScriptRoot 'CloseTorb.cpp') /link msi.lib user32.lib advapi32.lib version.lib ('/IMPLIB:'+(Join-Path $output 'CloseTorb.lib'))
    if($LASTEXITCODE){throw 'TORB setup close helper build failed'}
} finally { $env:PATH=$original.PATH; $env:INCLUDE=$original.INCLUDE; $env:LIB=$original.LIB }
