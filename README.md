<p align="center">
  <img src="Assets/ramnap-brand.png" alt="RAMnap" width="220">
</p>

<h1 align="center">RAMnap</h1>

<p align="center">
  Tidurkan app background, bangunkan saat dibutuhkan.<br>
  Program tray Windows yang menekan penggunaan RAM tanpa menutup app atau tab apa pun.
</p>

<p align="center">
  <a href="https://github.com/adnan207/RAMnap/actions/workflows/ci.yml"><img src="https://github.com/adnan207/RAMnap/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="docs/ramnap-before.png" alt="Task Manager sebelum RAMnap" width="520">
  <img src="docs/ramnap-after.png" alt="Task Manager sesudah RAMnap" width="520">
</p>

<p align="center">Task Manager sebelum dan sesudah RAMnap mengelola proses background.</p>

<p align="center">
  <img src="docs/dashboard.png" alt="Dashboard RAMnap versi terbaru" width="860">
</p>

## Fitur

- **Dashboard per aplikasi**: grup proses per app lengkap dengan RAM yang dipakai, jumlah proses, status dan keterangan dalam bahasa manusia (Aktif, Diam, Terbuka, Deep-sleep).
- **Trim working set**: halaman idle proses background didorong keluar RAM ke pagefile atau memory compression. Angka di Task Manager turun, pekerjaan tidak berhenti.
- **Deep-sleep**: proses app yang benar-benar idle dibekukan. State utuh dan app bangun otomatis dalam hitungan detik saat kembali dibuka atau masuk foreground.
- **Mode hemat**: EcoQoS dan prioritas rendah membatasi kecepatan proses background yang dipilih.
- **Aksi per app**: Tidurkan, Bangunkan, Trim, Mode hemat, dan Kunci dari tabel dashboard.
- **Aksi global**: Tidurkan diam (semua yang idle) dan Bangunkan semua.
- **Otomatis**: app background yang idle selama durasi yang disetel akan deep-sleep sendiri. Trim darurat berjalan saat RAM menyentuh batas yang disetel.
- **Tray**: klik X menyembunyikan dashboard ke tray, program tetap berjalan. Klik dua kali ikon tray untuk membuka lagi, keluar sepenuhnya dari menu tray.
- **Tab Proses, Riwayat, Pengaturan**: tabel diperbesar, catatan aktivitas, dan pengaturan otomatis dalam satu window.

## Pengaman

Pekerjaan aktif tidak disentuh:

- App foreground dan app dengan window yang masih terlihat tidak pernah dibekukan.
- Grup yang CPU atau I/O-nya aktif (download, export, rendering) terdeteksi aktif dan tidak ditidurkan.
- **Spotify, Brave, Chrome, dan Edge tidak pernah di-auto-suspend**, musik dan proses network browser tetap hidup. Ketiganya hanya bisa di-trim, atau di-suspend manual.
- Pemilik socket TCP LISTEN (dev server Node, Bun, dan sejenisnya) tidak pernah dibekukan.
- Tombol **Kunci** per grup: grup terkunci tidak disentuh otomatis sama sekali.
- Proses sistem (Defender, DWM, Explorer, csrss, dan sejenisnya) tidak pernah disentuh.

## Download

Untuk Windows 10 atau 11, x64. Tidak perlu .NET Runtime di komputer target.

1. Unduh `RAMnap-Setup.exe` dari [Release terbaru](https://github.com/adnan207/RAMnap/releases/latest) dan jalankan.
2. Installer memasang RAMnap ke `%LOCALAPPDATA%\Programs\RAMnap` (per-user, tanpa perlu admin), membuat shortcut di Start Menu, dan menawarkan opsi **startup**: RAMnap ikut berjalan otomatis (mode `--background`, langsung ke tray) setiap login Windows lewat key `HKCU\...\Run` — terlihat di Task Manager tab Startup.
3. Klik X untuk menyembunyikan dashboard ke tray. Program tetap berjalan di tray sampai dipilih keluar dari menu tray. Uninstall lewat Settings > Apps; file setting di `%LOCALAPPDATA%\RAMnap\settings.json` tidak ikut terhapus.

Setup belum ditandatangani digital, jadi Windows SmartScreen mungkin menampilkan peringatan saat pertama dijalankan. Pilih **More info** lalu **Run anyway** bila Anda yakin mengunduh dari repo ini.

Untuk pengguna yang clone repo ini, `install.ps1` memasang binary yang sama plus startup yang sama tanpa installer.

## Cara menjalankan dari source

Build di folder `dist` adalah single-file self-contained:

```
dist\RAMnap.exe
```

Atau pasang sebagai program yang mulai bersama Windows:

```
.\install.ps1
.\uninstall.ps1
```

## Pembaruan otomatis

RAMnap yang sudah terpasang memeriksa rilis baru sendiri lewat
`latest.json` di release GitHub terbaru (maksimal sekali per 24 jam, bisa
dimatikan di tab **Pengaturan**). Saat versi baru tersedia:

- Start normal: dialog pembaruan muncul sendiri, berisi daftar perubahan
  versi baru, ukuran installer, dan tanggal rilis.
- Start senyap saat login Windows (`--background`): cukup notifikasi balloon
  tray; dialog muncul begitu dashboard dibuka. Item menu tray **Pembaruan …
  tersedia** selalu ada selama pembaruan belum dipasang.
- **Unduh & Pasang**: installer diunduh ke `%LOCALAPPDATA%\RAMnap\updates\`
  dengan progres, SHA256-nya dicocokkan dengan yang tertulis di `latest.json`,
  lalu installer dijalankan. RAMnap menutup diri lewat jalur keluar graceful
  (semua proses deep-sleep dibangunkan dulu), jadi tidak ada yang tertinggal
  beku.
- **Nanti**: ditawarkan lagi 7 hari kemudian.
- **X Abaikan versi ini**: versi itu tidak ditawarkan lagi sampai versi
  berikutnya rilis. Rilis yang ditandai `mandatory` di `latest.json` tidak bisa
  diabaikan (tombol X mati).

Tombol **Periksa pembaruan** di tab Pengaturan (atau menu tray) memeriksa
sekarang juga. Versi yang sedang terpasang tampil di baris yang sama.

Untuk menguji alurnya tanpa rilis sungguhan, arahkan `RAMNAP_UPDATE_FEED` ke
URL `latest.json` lain, misalnya dari server lokal:

```powershell
$env:RAMNAP_UPDATE_FEED = "http://127.0.0.1:8765/latest.json"
.\dist\RAMnap.exe
```

## Pengaturan

Tersimpan di `%LOCALAPPDATA%\RAMnap\settings.json`:

- auto deep-sleep aktif atau mati
- trim darurat aktif atau mati
- detik idle sebelum deep-sleep otomatis (default 60)
- batas RAM untuk trim darurat dalam persen (default 90)
- daftar grup yang dikunci
- daftar grup yang tidak pernah di-auto-suspend
- cek pembaruan otomatis aktif atau mati, waktu cek terakhir, versi yang
  diabaikan, dan batas tunda "Nanti"

Proses yang sedang di-deep-sleep dicatat di `suspended.json` di folder yang sama, ditulis **sebelum** proses dibekukan. Bila RAMnap crash atau ditutup paksa, startup berikutnya membaca daftar itu dan langsung membangunkan semuanya (pid diverifikasi dari nama + waktu mulai proses agar tidak salah membangunkan proses lain yang memakai ulang pid), lalu membersihkan daftarnya.

## Mode diagnostik

```
RAMnap.exe --selftest
RAMnap.exe --grouptest gemini
```

`--selftest` mengambil snapshot grup dan menguji trim, suspend, resume pada proses ping kosong. `--grouptest <grup>` melakukan trim dan suspend pada satu grup lalu resume, lengkap dengan pengukuran before dan after. Hasil ditulis ke `selftest-result.txt` dan `grouptest-result.txt` di folder exe.

Mode pemulihan untuk skrip install/uninstall: `RAMnap.exe --wake-all` membangunkan semua proses yang tercatat di `suspended.json` lalu keluar (exit code 2 bila ada yang gagal dibangunkan), dan `RAMnap.exe --exit` meminta instance yang sedang berjalan keluar secara graceful — jalur yang sama dengan menu tray "Keluar", bukan force-kill.

## Build dari source

Butuh .NET SDK 8 atau lebih baru. Tidak ada dependensi NuGet eksternal.

```
.\publish.ps1
```

Perintah itu menghasilkan `dist\RAMnap.exe` untuk Windows x64. Untuk membuat installer-nya (`dist-installer\RAMnap-Setup.exe`, butuh Inno Setup 6 — otomatis dipasang lewat winget bila belum ada):

```
.\build-installer.ps1
```

Untuk build biasa:

```
dotnet build -c Release
```

## Struktur proyek

| Path | Isi |
|---|---|
| `Program.cs` | Entry point, mode selftest/grouptest/wake-all/exit, single-instance, recovery startup |
| `UI/MainForm.cs` | Dashboard WinForms: layout, navigasi tab, tick, aksi global, pengaturan, log |
| `UI/MainForm.List.cs` | Tabel grup: refresh daftar, ikon per app, status ("Deep-sleep", "Diam", …), owner-draw |
| `UI/MainForm.Tray.cs` | Tray icon + menu, sinyal keluar graceful, closing (resume-all lalu keluar) |
| `UI/MainForm.Update.cs` | Cek pembaruan latar belakang, balloon tray, dialog pembaruan, kebijakan Nanti/X |
| `UI/UpdateDialog.cs` | Dialog pembaruan: daftar perubahan, unduh dengan progres, SHA256, jalankan installer |
| `Core/UpdateService.cs` | Ambil `latest.json`, bandingkan versi, unduh installer, verifikasi SHA256 |
| `UI/Controls/` | Kontrol kustom: `HeroPanel`, `RamButton`, `NavTabButton`, `DarkCheckBox`, `DarkNumericUpDown`, `ListEmptyPainter` |
| `UI/Theme.cs` | Palet warna dan helper bentuk (rounded rect) bersama |
| `Core/Models.cs` | Model snapshot, grup proses, dan pengaturan |
| `Core/SnapshotService.cs` | Mengambil snapshot proses dan status memori sistem |
| `Core/RamEngine.cs` | Keputusan trim, suspend, eco, dan pengaman per grup |
| `Core/SuspendedProcessStore.cs` | Daftar proses beku persisten (`suspended.json`) + recovery orphan saat startup |
| `Core/AppSettingsStore.cs` | Load/save `settings.json` dengan error yang dilaporkan, bukan ditelan |
| `Native/NativeMethods.cs` | P/Invoke Windows: suspend, trim, EcoQoS, hook foreground, resume terperinci |
| `tests/` | Program repro terpisah untuk skenario sleep, wake, dan foreground |
| `Assets/` | Ikon aplikasi dan gambar brand |
| `installer/RAMnap.iss`, `build-installer.ps1` | Installer Inno Setup per-user + startup saat login |
| `install.ps1`, `uninstall.ps1` | Pasang dan lepas autostart saat login Windows tanpa installer |
| `docs/changelog.md` | Sumber daftar perubahan yang tampil di dialog pembaruan, per versi |
| `.github/workflows/release.yml` | Build installer + `latest.json` dan publikasi rilis GitHub |

## Lisensi

RAMnap dilisensikan di bawah [MIT License](LICENSE). Copyright © 2026 Adnan Syarif D.
