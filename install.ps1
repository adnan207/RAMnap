$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'dist\RAMnap.exe'
if (-not (Test-Path -LiteralPath $source)) { throw 'dist\RAMnap.exe belum ada. Jalankan .\publish.ps1 terlebih dahulu.' }
# Binary dipisah dari folder data (%LOCALAPPDATA%\RAMnap\settings.json) supaya uninstall tidak menghapus setting
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\RAMnap'
$target = Join-Path $installDir 'RAMnap.exe'
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Get-Process -Name RAMnap -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
for ($i = 0; $i -lt 50 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
Copy-Item -LiteralPath $source -Destination $target -Force
# Migrasi dari cara lama (Scheduled Task) ke HKCU Run
Unregister-ScheduledTask -TaskName 'RAMnap' -Confirm:$false -ErrorAction SilentlyContinue
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-ItemProperty -Path $runKey -Name 'RAMnap' -Value "`"$target`" --background" -PropertyType String -Force | Out-Null
Start-Process -FilePath $target -ArgumentList '--background'
Write-Host "RAMnap terpasang: $target (startup via HKCU Run)"
