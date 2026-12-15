$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'RAMnap.csproj'
$output = Join-Path $PSScriptRoot 'dist'
if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $output
Write-Host "Standalone build: $output\RAMnap.exe"
