$ErrorActionPreference = 'Stop'

# Versi dari RAMnap.csproj (<Version>), fallback 1.0.0
$csproj = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RAMnap.csproj'))
$version = $csproj.Project.PropertyGroup.Version
if (-not $version) { $version = '1.0.0' }

# 1. Publish single-file ke dist\
& (Join-Path $PSScriptRoot 'publish.ps1')
$exe = Join-Path $PSScriptRoot 'dist\RAMnap.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'dist\RAMnap.exe tidak terbuat. Publish gagal.' }

# 2. Cari Inno Setup compiler (ISCC)
$isccCandidates = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
)
$iscc = $isccCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $iscc) {
    Write-Host 'ISCC tidak ditemukan, memasang Inno Setup lewat winget (per-user)...'
    winget install --id JRSoftware.InnoSetup -e --silent --accept-package-agreements --accept-source-agreements --scope user | Out-Null
    $iscc = $isccCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $iscc) { throw 'Inno Setup (ISCC.exe) tidak ditemukan. Pasang manual: https://jrsoftware.org/isdl.php lalu jalankan ulang script ini.' }

# 3. Kompilasi installer ke dist-installer\RAMnap-Setup.exe
$script = Join-Path $PSScriptRoot 'installer\RAMnap.iss'
& $iscc "/DAppVersion=$version" $script
if ($LASTEXITCODE -ne 0) { throw "ISCC gagal dengan exit code $LASTEXITCODE" }

$setup = Join-Path $PSScriptRoot 'dist-installer\RAMnap-Setup.exe'
if (-not (Test-Path -LiteralPath $setup)) { throw 'RAMnap-Setup.exe tidak terbuat.' }
$size = [math]::Round((Get-Item -LiteralPath $setup).Length / 1MB, 1)
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
Write-Host "Installer: $setup ($size MB, versi $version)"
Write-Host "SHA256: $hash"
