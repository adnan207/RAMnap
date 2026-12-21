$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'dist\RAMnap.exe'
if (-not (Test-Path -LiteralPath $source)) { throw 'dist\RAMnap.exe belum ada. Jalankan .\publish.ps1 terlebih dahulu.' }
# Binary dipisah dari folder data (%LOCALAPPDATA%\RAMnap\settings.json) supaya uninstall tidak menghapus setting
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\RAMnap'
$target = Join-Path $installDir 'RAMnap.exe'
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Penghentian graceful: minta instance yang berjalan keluar lewat sinyal bernama
# (RAMnap.exe --exit, jalur yang sama dengan menu tray "Keluar") sehingga semua
# proses beku dibangunkan dulu. Bila UI macet dan tidak merespons, binary baru
# (di $source) membangunkan proses dari suspended.json via --wake-all.
# TIDAK ADA force-kill: bila RAMnap masih hidup setelah semua itu, instalasi
# dibatalkan dan user diminta menutup RAMnap secara manual.
function Stop-RamnapGracefully {
    if (-not (Get-Process -Name RAMnap -ErrorAction SilentlyContinue)) { return }
    Write-Host 'RAMnap sedang berjalan; meminta keluar secara baik-baik...'
    # Binary WinExe: & tidak menunggu selesai, jadi pakai Start-Process -Wait.
    Start-Process -FilePath $source -ArgumentList '--exit' -Wait -PassThru | Out-Null
    for ($i = 0; $i -lt 100 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    if (Get-Process -Name RAMnap -ErrorAction SilentlyContinue) {
        Write-Host 'RAMnap tidak merespons sinyal keluar; membangunkan proses beku lewat --wake-all...'
        Start-Process -FilePath $source -ArgumentList '--wake-all' -Wait -PassThru | Out-Null
        for ($i = 0; $i -lt 50 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    }
    if (Get-Process -Name RAMnap -ErrorAction SilentlyContinue) {
        throw 'RAMnap masih berjalan (kemungkinan macet). Proses beku sudah dibangunkan sebisa mungkin; tutup RAMnap lewat ikon tray (klik kanan > Keluar) lalu jalankan install.ps1 lagi. Instalasi dibatalkan tanpa force-kill.'
    }
}
Stop-RamnapGracefully
Copy-Item -LiteralPath $source -Destination $target -Force
# Migrasi dari cara lama (Scheduled Task) ke HKCU Run
Unregister-ScheduledTask -TaskName 'RAMnap' -Confirm:$false -ErrorAction SilentlyContinue
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-ItemProperty -Path $runKey -Name 'RAMnap' -Value "`"$target`" --background" -PropertyType String -Force | Out-Null
Start-Process -FilePath $target -ArgumentList '--background'
Write-Host "RAMnap terpasang: $target (startup via HKCU Run)"
