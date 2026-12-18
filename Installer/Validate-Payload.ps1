param([Parameter(Mandatory)][string]$Payload, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Core') { throw 'Payload validation requires PowerShell 7 or later (pwsh).' }
foreach ($relative in @('TORB.exe', 'TORB.dll', 'TORB.Core.dll', 'TORB.pri', 'Microsoft.UI.Xaml.dll', 'Microsoft.WindowsAppRuntime.Bootstrap.dll', 'System.Private.CoreLib.dll', 'TORB.runtimeconfig.json', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.Core.Projection.dll', 'WebView2Loader.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $Payload $relative) -PathType Leaf)) { throw "Incomplete self-contained payload: $relative" }
}
$assembly = Join-Path $Payload 'TORB.dll'
$actualVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($assembly).ProductVersion.Split('+')[0]
if ($actualVersion -ne $Version) { throw "Payload version $actualVersion does not match installer version $Version" }
$stream = [IO.File]::OpenRead($assembly)
$reader = [System.Reflection.PortableExecutable.PEReader]::new($stream)
try {
    $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($reader)
    $hasXamlMetadata = $false
    foreach ($handle in $metadata.TypeDefinitions) {
        $definition = $metadata.GetTypeDefinition($handle)
        if ($metadata.GetString($definition.Name) -ne 'DesktopApplication') { continue }
        foreach ($implementation in $definition.GetInterfaceImplementations()) {
            $implemented = $metadata.GetInterfaceImplementation($implementation).Interface
            if ($implemented.Kind -ne [System.Reflection.Metadata.HandleKind]::TypeReference) { continue }
            $reference = $metadata.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$implemented)
            if ($metadata.GetString($reference.Name) -eq 'IXamlMetadataProvider' -and $metadata.GetString($reference.Namespace) -eq 'Microsoft.UI.Xaml.Markup') { $hasXamlMetadata = $true }
        }
    }
    # A successful compile without generated XAML metadata still crashes at the first control initialization.
    if (-not $hasXamlMetadata) { throw 'Generated WinUI IXamlMetadataProvider is missing from the actual published assembly.' }
} finally { $reader.Dispose(); $stream.Dispose() }
Write-Output "Validated self-contained WinUI payload $Version and compiled XAML metadata. Actual startup must also be checked."
