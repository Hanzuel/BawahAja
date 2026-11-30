# BawahSaja

**BawahSaja** adalah aplikasi *floating dock* ala macOS untuk Windows yang ringan di RAM (target pemakaian di bawah 30–50 MB), dibangun menggunakan C# dan WPF (.NET).

Aplikasi ini menggabungkan daftar aplikasi favorit (*pinned apps*) dengan aplikasi yang sedang aktif berjalan, lengkap dengan animasi pembesaran ikon (*magnification*) yang mulus dan dukungan ikon beresolusi tinggi tanpa membebani sistem.

---

## Fitur Utama

- **Ringan & Native Windows:** Dibangun di atas .NET WPF tanpa *browser engine* berat.
- **Animasi Magnification Mulus:** Efek pembesaran ikon berbasis *lerp* yang responsif mengikuti gerakan kursor.
- **Ikon Tajam (Jumbo Icon Extraction):** Mengambil ikon aplikasi beresolusi tinggi (`256x256`) langsung dari sistem Windows dengan *caching* memori.
- **Deteksi Aplikasi Aktif:** Otomatis menampilkan aplikasi yang sedang terbuka beserta indikator titik di bawah ikon, serta mendukung klik untuk fokus atau *minimize/restore* jendela.
- **Tidak Mengganggu `Alt + Tab`:** Disembunyikan dari *window switcher* Windows (`WS_EX_TOOLWINDOW`) dan diposisikan rapi tepat di atas *taskbar* (`SystemParameters.WorkArea`).
- **Konfigurasi JSON:** Daftar aplikasi *pinned* disimpan dalam format JSON sehingga mudah diedit sesuai kebutuhan masing-masing.

---

## Prasyarat (Requirements)

Pastikan di PC/laptop Windows kamu sudah terpasang:
- **OS:** Windows 10 atau Windows 11
- **.NET SDK:** versi **.NET 8.0** (atau sesuai *TargetFramework* pada `BawahSaja.csproj`) — [Unduh .NET SDK](https://dotnet.microsoft.com/download)
- **Git** (opsional, untuk *clone* repositori)

Cek versi .NET di terminal/PowerShell:
```powershell
dotnet --version