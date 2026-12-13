# Video Wallpaper

Aplikasi Windows untuk menjadikan video sebagai wallpaper desktop (diputar di belakang ikon desktop),
lengkap dengan playlist dan slideshow banyak video.

## Cara pakai
1. Jalankan `VideoWallpaper.exe`. Tidak perlu install; cukup Windows 10/11 (memakai .NET Framework 4.8
   dan Windows Media Player yang sudah bawaan Windows).
2. Klik **+ Tambah video** / **+ Tambah folder**, atau seret file/folder video ke daftar.
3. Klik **Pasang Wallpaper**.
4. Menutup jendela tidak menghentikan wallpaper. Aplikasi tetap berjalan di ikon tray (pojok kanan bawah).
   Klik kanan ikon itu untuk menu Berikutnya / Jeda / Hentikan / Keluar.

## Fitur
- Playlist: tambah file/folder (termasuk subfolder), drag & drop, hapus, ubah urutan.
  Klik dua kali sebuah video untuk langsung memutarnya.
- Slideshow: ganti video saat video selesai, atau setiap N menit (video di-loop sampai waktunya ganti).
- Acak urutan (shuffle) dan efek transisi fade (eksperimental).
- Mode layar: *Penuhi layar* (crop, tanpa bingkai hitam) atau *Pas di layar* (letterbox).
- Multi-monitor: semua monitor (video sama) atau monitor utama saja.
- Suara: mute (default) atau atur volume.
- Jeda otomatis saat ada jendela fullscreen/maximize, supaya hemat CPU/GPU dan baterai.
- Jalankan otomatis saat Windows mulai (masuk ke tray dan langsung memutar).
- Pasang ulang otomatis jika Explorer restart atau resolusi/monitor berubah.
- Saat dihentikan, wallpaper Windows yang asli muncul kembali.

## Format video
Semua format yang bisa diputar Windows Media Player di PC Anda. Yang paling aman adalah **MP4 (H.264)**.
HEVC/H.265 butuh "HEVC Video Extensions", WebM/VP9 butuh "VP9/Web Media Extensions" dari Microsoft Store.
Windows edisi "N" butuh "Media Feature Pack".

## Catatan
- Pengaturan disimpan di `%AppData%\VideoWallpaper\settings.json`.
- Windows 11 24H2 ke atas mengubah struktur desktop. Aplikasi ini punya jalur khusus untuk versi itu.
  Kalau video tidak muncul di belakang ikon, beri tahu versi Windows Anda (Win+R lalu ketik `winver`).

## Source code
Folder `source` berisi kode C# (WinForms, .NET Framework 4.8). `build.sh` dipakai untuk build ulang.
