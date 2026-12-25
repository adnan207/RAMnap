# Changelog

## 1.2.2 — 2026-12-25

- Perbaiki artefak garis vertikal saat jendela diperlebar pada Dashboard, Settings, dan History dengan `ResizeRedraw`.
- Gunakan Windows 11 DWM rounded corners dan native `WM_NCLBUTTONDOWN` untuk resize lebih mulus.
- Perbaiki animasi fade perpindahan tema gelap/terang (`520ms` cubic ease-in-out).
- Rapikan hover/scrollbar tema gelap di tab Processes, padding Settings, dan perataan tombol `×`.

Setiap rilis wajib punya satu bagian `## <versi>` di sini. Workflow rilis
membaca bagian yang cocok dengan `<Version>` di `RAMnap.csproj` dan memakainya
sebagai daftar perubahan yang tampil di dialog pembaruan dalam aplikasi.

## 1.2.0 — 2026-12-25

- Dashboard baru dengan tema Senja Malam dan Siang Kertas, empat warna aksen, serta bahasa Indonesia dan English.
- Tambah peta modul RAM, waveform tekanan memori, inspector proses, dan kontrol stepper datar.
- Perbaiki exception saat kembali ke Dashboard setelah membuka Riwayat.
- Rapikan log aktivitas agar teks membungkus dan tetap terbaca.

## 1.2.1 — 2026-12-25

- Haluskan sudut jendela dan samakan border dengan tema aktif.
- Tambahkan animasi geser tombol tema dan pulse status aktif.
- Terapkan pergantian bahasa langsung ke seluruh daftar dan ringkasan.
- Rapikan layout dashboard saat ukuran jendela berubah.

## 1.1.0 — 2026-12-21

- Pembaruan dalam aplikasi: RAMnap memeriksa rilis baru sendiri, tanpa perlu unduh manual dari GitHub.
- Pemberitahuan saat aplikasi pertama dijalankan, termasuk saat start senyap lewat login Windows (balloon tray).
- Dialog pembaruan berisi daftar perubahan versi baru, ukuran installer, dan tanggal rilis.
- Tombol Unduh & Pasang langsung di aplikasi: installer diunduh dengan progres, diverifikasi SHA256, lalu dijalankan otomatis.
- Opsi Nanti (ditawarkan lagi 7 hari) dan Abaikan versi ini (ditawarkan lagi saat versi berikutnya rilis).
- Pemeriksaan otomatis sekali per 24 jam, bisa dimatikan di tab Pengaturan, dan tombol Periksa pembaruan untuk cek manual.
- Versi aplikasi kini terlihat di tab Pengaturan.
- Installer menutup instance lama lewat jalur keluar graceful, jadi proses yang sedang deep-sleep tidak tertinggal beku.

## 1.0.0 — 2026-12-20

- Rilis pertama: dashboard per aplikasi, trim working set, deep-sleep, mode hemat EcoQoS, aksi global, tray, dan pengaturan otomatis.
