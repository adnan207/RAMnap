$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'dist\RAMnap.exe'
if (-not (Test-Path -LiteralPath $source)) { throw 'dist\RAMnap.exe belum ada. Jalankan .\publish.ps1 terlebih dahulu.' }
$installDir = Join-Path $env:LOCALAPPDATA 'RAMnap'
$target = Join-Path $installDir 'RAMnap.exe'
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Get-Process -Name RAMnap -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250
Copy-Item -LiteralPath $source -Destination $target -Force
$taskName = 'RAMnap'
$account = "$env:USERDOMAIN\$env:USERNAME"
$action = New-ScheduledTaskAction -Execute $target -Argument '--background'
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $account
$principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Force | Out-Null
Start-Process -FilePath $target -ArgumentList '--background'
Write-Host "RAMnap terpasang: $target"
