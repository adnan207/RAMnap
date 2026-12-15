$ErrorActionPreference = 'Stop'
Unregister-ScheduledTask -TaskName 'RAMnap' -Confirm:$false -ErrorAction SilentlyContinue
Get-Process -Name RAMnap -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
$installDir = Join-Path $env:LOCALAPPDATA 'RAMnap'
if (Test-Path -LiteralPath $installDir) { Remove-Item -LiteralPath $installDir -Recurse -Force }
Write-Host 'RAMnap startup dan binary terhapus.'
