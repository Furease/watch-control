# Watch Control — Amazfit Active 2 Round → Windows PC (Direct BLE)

Aplikasi custom untuk mengendalikan komputer **Windows** secara langsung dari smartwatch **Amazfit Active 2 (Round 466×466, Zepp OS 4.5 / API Level 3.0+)** melalui koneksi **Direct Bluetooth Low Energy (BLE)** — tanpa perantara HP dan tanpa perlu menginstal aplikasi permanen di Windows (cukup 1 file portable `WatchControlServer.exe`).

## Fitur Utama

1. **Touchpad** — Geser jari untuk menggerakkan kursor, tap untuk klik kiri, double-tap untuk double-click, tombol klik kanan, mode **Scroll**, dan **Drag Lock**.
2. **Gyro Air Mouse** — Gerakkan pergelangan tangan untuk mengarahkan kursor dengan auto-kalibrasi drift (0.5 detik), tombol **Pause/Resume (Clutch)**, **Reset/Recenter**, pengatur sensitivitas (`1.0x / 1.5x / 2.2x`), dan dukungan tangan kiri/kanan (`L-WR / R-WR`).
3. **Mode Presentasi (Slides)** — Tombol raksasa `< PREV` dan `NEXT >`, `F5` (Start), `ESC` (Exit), `BLACK (B)`, serta toggle **Gyro Pointer** untuk menunjuk elemen di layar saat presentasi.
4. **Kontrol Media** — `Play / Pause`, `Prev / Next Track`, `Vol +`, `Vol -`, dan `Mute`.

---

## Struktur Proyek

```text
watch-control/
├── docs/
│   └── protocol.md             # Spesifikasi protokol biner BLE GATT
├── pc-server/                  # Server BLE GATT + Win32 SendInput Windows (C# native)
│   ├── build.ps1               # Compile WatchControlServer.exe via csc.exe bawaan Windows
│   ├── run.ps1                 # Build (jika perlu) & jalankan server BLE
│   ├── test.ps1                # Jalankan automated unit test PC Server
│   ├── bin/WatchControlServer.exe
│   └── src/                    # Protocol.cs, GyroProcessor.cs, InputInjector.cs, BleGattServer.cs, Program.cs, Tests.cs
└── watch-app/                  # Mini Program Zepp OS (Amazfit Active 2 Round 466x466)
    ├── app.json                # Target deviceSource Amazfit Active 2 Round + permission gyroscope
    ├── app.js                  # Global BLE manager & penyimpanan MAC terakhir
    ├── page/                   # index.js, touchpad.js, gyro.js, presentation.js, media.js
    ├── utils/                  # constants.js, protocol.js, ble-manager.js, haptic.js
    └── tests/                  # protocol.test.mjs (Node.js unit test)
```

---

## 1. Menjalankan PC Companion Server (Windows System Tray)

Pastikan **Bluetooth Windows dalam keadaan menyala** (tidak perlu pairing manual di Settings Windows!).

### Cara Tanpa Command (Direkomendasikan)
1. Buka folder `d:\Work\watch-control\pc-server\bin\` dan **double-click `WatchControlServer.exe`** (langsung berjalan senyap di **System Tray** pojok kanan bawah taskbar tanpa jendela terminal).
2. **Klik kanan ikon Watch Control di System Tray** untuk:
   - Melihat status BLE & **Copy Bluetooth MAC** PC Anda.
   - Mengatur **Sensitivity** (`0.6x`–`2.4x`) serta **Invert Gyro X/Y** (tersimpan otomatis).
   - Mengaktifkan **Start with Windows** — server otomatis aktif setiap kali komputer dinyalakan, tanpa perlu dibuka manual lagi!
   - **Restart BLE Server** atau **Exit**.
   - *(Warna titik pada ikon tray: **Oranye** = BLE siap menunggu jam, **Hijau** = sedang menerima input dari jam, **Abu-abu** = BLE offline.)*

### Cara via PowerShell / Mode Debug Konsol
```powershell
cd d:\Work\watch-control\pc-server
.\run.ps1                 # Jalankan di System Tray
.\run.ps1 -Console        # Jalankan dengan log terminal interaktif
.\run.ps1 -DryRun         # Mode log saja tanpa menggerakkan kursor
.\run.ps1 -Rebuild        # Kompilasi ulang lalu jalankan
```

---

## 2. Cara Install (Sideload) Aplikasi ke Amazfit Active 2

### Prasyarat (Sekali Saja)
1. Buat akun developer gratis di **Zepp Developer Console**: `https://console.zepp.com`.
2. Aktifkan **Developer Mode** di **Zepp App (HP Android)**:
   - Buka **Zepp App** → tab **Profile** → **Settings** → **About**.
   - Ketuk **logo Zepp 7 kali berturut-turut** hingga muncul konfirmasi *Developer Mode aktif*.
   - Kembali ke **Profile**, menu **Developer Mode** akan muncul.

### Build & Deploy ke Jam via QR Code
```powershell
cd d:\Work\watch-control\watch-app

# 1. Install dependensi (sudah terpasang jika mengikuti build ini)
npm install

# 2. Login ke akun Zepp Developer (membuka browser untuk otorisasi)
npm run login

# 3. Generate QR Code preview untuk Amazfit Active 2 Round
npm run preview
```

4. Di HP Android, buka **Zepp App → Profile → Developer Mode → ikon Scan (pojok kanan atas)**.
5. Pindai **QR Code** yang muncul di terminal PC, lalu ketuk **Install**.
6. Aplikasi **Watch Control** akan langsung terpasang di daftar aplikasi Amazfit Active 2 Anda!

*(Untuk debugging real-time saat mengembangkan kode, gunakan `npm run bridge` lalu aktifkan menu **Bridge** di Zepp App Developer Mode. Wrapper `scripts/zeus.js` dan pin `@zeppos/zeus-cli@1.7.10` sudah dikonfigurasi agar langsung berjalan di Node.js 20 tanpa instalasi global.)*

---

## 3. Cara Penggunaan & Pemetaan 2 Tombol Fisik

1. Jalankan `.\pc-server\run.ps1` di PC Windows.
2. Buka **Watch Control** di Amazfit Active 2 → ketuk **SCAN PC BLE**.
3. Pilih PC Anda dari daftar (cocokkan Nama atau alamat MAC yang tampil di terminal PC).
4. Setelah terhubung pertama kali, alamat MAC PC disimpan otomatis — lain kali cukup tekan **CONNECT** (1 ketuk)!

### Pemetaan Tombol Fisik Amazfit Active 2

| Mode | Tombol Fisik Atas (Klik) | Tombol Fisik Atas (Tahan) | Tombol Fisik Bawah (Klik) | Tombol Fisik Bawah (Tahan) |
| :--- | :--- | :--- | :--- | :--- |
| **Touchpad** | Left Click *(2× = Double Click)* | Kembali ke Menu | Right Click | Toggle Drag Lock |
| **Gyro Air Mouse** | Left Click *(2× = Double Click)* | Kembali ke Menu | Right Click | Pause / Resume Gyro |
| **Slides** | Next Slide (`→`) | Kembali ke Menu | Prev Slide (`←`) | Toggle Gyro Pointer |
| **Media** | Volume Up | Kembali ke Menu | Volume Down | Mute |

> **Tip:** Pada mode **Gyro Air Mouse**, klik kiri/kanan memakai **tombol fisik** sangat disarankan agar kursor tidak bergeser akibat sentuhan jari di layar.

---

## 4. Menjalankan Automated Tests

```powershell
# Unit test PC Server (C# WinRT/Win32 protocol & gyro filter)
powershell -ExecutionPolicy Bypass -File d:\Work\watch-control\pc-server\test.ps1

# Unit test Watch App (JS protocol encoder & math)
cd d:\Work\watch-control\watch-app
npm test

# Verifikasi build paket Zepp OS (.zab)
npm run build
```
