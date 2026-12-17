$ErrorActionPreference = 'Stop'
Unregister-ScheduledTask -TaskName 'RAMnap' -Confirm:$false -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'RAMnap' -ErrorAction SilentlyContinue
Get-Process -Name RAMnap -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
for ($i = 0; $i -lt 50 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
# Hanya folder binary yang dihapus; setting di %LOCALAPPDATA%\RAMnap\settings.json dipertahankan,
# termasuk binary lama dari install.ps1 versi sebelumnya di folder data.
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\RAMnap'
if (Test-Path -LiteralPath $installDir) { Remove-Item -LiteralPath $installDir -Recurse -Force }
$oldBinary = Join-Path $env:LOCALAPPDATA 'RAMnap\RAMnap.exe'
if (Test-Path -LiteralPath $oldBinary) { Remove-Item -LiteralPath $oldBinary -Force }
Write-Host 'RAMnap startup dan binary terhapus. Setting di %LOCALAPPDATA%\RAMnap\settings.json tetap ada.'
