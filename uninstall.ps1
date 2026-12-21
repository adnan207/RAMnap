$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\RAMnap'
$target = Join-Path $installDir 'RAMnap.exe'

# Penghentian graceful SEBELUM binary/folder dihapus: minta instance yang
# berjalan keluar lewat sinyal bernama (RAMnap.exe --exit, jalur yang sama
# dengan menu tray "Keluar") sehingga semua proses beku dibangunkan dulu.
# Bila tidak merespons, --wake-all membangunkan proses dari suspended.json
# langsung dari disk. TIDAK ADA force-kill: bila RAMnap masih hidup setelah
# semua itu, uninstall dibatalkan dan user diminta menutupnya manual.
function Stop-RamnapGracefully {
    if (-not (Get-Process -Name RAMnap -ErrorAction SilentlyContinue)) { return }
    if (-not (Test-Path -LiteralPath $target)) {
        throw 'RAMnap masih berjalan tetapi binary-nya tidak ditemukan di tempat pemasangan. Tutup RAMnap lewat ikon tray (klik kanan > Keluar) lalu jalankan uninstall.ps1 lagi.'
    }
    Write-Host 'RAMnap sedang berjalan; meminta keluar secara baik-baik...'
    # Binary WinExe: & tidak menunggu selesai, jadi pakai Start-Process -Wait.
    Start-Process -FilePath $target -ArgumentList '--exit' -Wait -PassThru | Out-Null
    for ($i = 0; $i -lt 100 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    if (Get-Process -Name RAMnap -ErrorAction SilentlyContinue) {
        Write-Host 'RAMnap tidak merespons sinyal keluar; membangunkan proses beku lewat --wake-all...'
        Start-Process -FilePath $target -ArgumentList '--wake-all' -Wait -PassThru | Out-Null
        for ($i = 0; $i -lt 50 -and (Get-Process -Name RAMnap -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    }
    if (Get-Process -Name RAMnap -ErrorAction SilentlyContinue) {
        throw 'RAMnap masih berjalan (kemungkinan macet). Proses beku sudah dibangunkan sebisa mungkin; tutup RAMnap lewat ikon tray (klik kanan > Keluar) lalu jalankan uninstall.ps1 lagi. Uninstall dibatalkan tanpa force-kill.'
    }
}
Stop-RamnapGracefully
Unregister-ScheduledTask -TaskName 'RAMnap' -Confirm:$false -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'RAMnap' -ErrorAction SilentlyContinue
# Hanya folder binary yang dihapus; setting di %LOCALAPPDATA%\RAMnap\settings.json dipertahankan,
# termasuk binary lama dari install.ps1 versi sebelumnya di folder data.
# suspended.json ikut dipertahankan: isinya kosong setelah penghentian graceful,
# dan bila entah bagaimana masih ada isinya, startup RAMnap berikutnya akan recovery.
if (Test-Path -LiteralPath $installDir) { Remove-Item -LiteralPath $installDir -Recurse -Force }
$oldBinary = Join-Path $env:LOCALAPPDATA 'RAMnap\RAMnap.exe'
if (Test-Path -LiteralPath $oldBinary) { Remove-Item -LiteralPath $oldBinary -Force }
Write-Host 'RAMnap startup dan binary terhapus. Setting di %LOCALAPPDATA%\RAMnap\settings.json tetap ada.'
