[CmdletBinding()]
param([string]$Dotnet='dotnet')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Dotnet run --project tests -c Release -- --render
    if ($LASTEXITCODE) {throw 'Tests failed'}
    & $Dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
    if ($LASTEXITCODE) {throw 'Publish failed'}
    Get-FileHash -LiteralPath 'dist/CodexOverlay.exe' -Algorithm SHA256
} finally {Pop-Location}
