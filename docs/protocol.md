# Spesifikasi Protokol Biner BLE GATT — Watch Control

Dokumen ini mendefinisikan antarmuka Bluetooth Low Energy (BLE) GATT antara **Amazfit Active 2 Round (BLE Master/Central)** dan **PC Companion Server Windows (BLE Peripheral / WinRT GATT Server)**.

## 1. GATT UUIDs

| Elemen | UUID | Properti | Proteksi |
| :--- | :--- | :--- | :--- |
| Primary Service | `7a657070-5743-4f4e-5452-4f4c00000001` | Primary | Unpaired (`Plain`) |
| Command Characteristic | `7a657070-5743-4f4e-5452-4f4c00000002` | `Write`, `WriteWithoutResponse` | `GattProtectionLevel.Plain` |
| Status Characteristic | `7a657070-5743-4f4e-5452-4f4c00000003` | `Read`, `Notify` (+ CCCD `2902`) | `GattProtectionLevel.Plain` |

> **Catatan:** Seluruh panjang paket adalah **2–7 byte**, jauh di bawah batas ATT MTU minimum (20 byte), sehingga tidak memerlukan negosiasi MTU panjang dan dapat dikirim pada interval koneksi BLE tercepat.

---

## 2. Format Paket Biner (Little-Endian)

Semua paket ditulis ke `Command Characteristic` (`...0002`):
- **Byte `0` (`seq`, `uint8`, 0–255 wrap-around):** Nomor urut paket. Dipakai oleh `SequenceDeduplicator` di PC (window 250 ms) untuk mencegah perintah diskrit (klik, slide, media) tereksekusi ganda.
- **Byte `1` (`opcode`, `uint8`):** Jenis perintah.

### Tabel Opcode

| Opcode | Nama | Ukuran | Layout Byte | Tipe Write BLE |
| :--- | :--- | :---: | :--- | :--- |
| `0x01` | `MOUSE_MOVE` | 6 B | `[seq:u8, 0x01, dx:i16LE, dy:i16LE]` | `WriteWithoutResponse` |
| `0x02` | `MOUSE_BUTTON` | 4 B | `[seq:u8, 0x02, btn:u8, act:u8]` | `WriteWithResponse` |
| `0x03` | `MOUSE_SCROLL` | 6 B | `[seq:u8, 0x03, vertical:i16LE, horizontal:i16LE]` | `WriteWithoutResponse` |
| `0x04` | `PRESENT_CMD` | 3 B | `[seq:u8, 0x04, cmd:u8]` | `WriteWithResponse` |
| `0x05` | `MEDIA_CMD` | 3 B | `[seq:u8, 0x05, cmd:u8]` | `WriteWithResponse` |
| `0x06` | `GYRO_DELTA` | 7 B | `[seq:u8, 0x06, yawDps10:i16LE, pitchDps10:i16LE, flags:u8]` | `WriteWithoutResponse` (atau `WithResponse` saat `recenter`) |
| `0x07` | `IMU_6DOF` | 16 B | `[seq:u8, 0x07, ax:i16LE, ay:i16LE, az:i16LE, gx10:i16LE, gy10:i16LE, gz10:i16LE, dtMs:u8, flags:u8]` | `WriteWithoutResponse` (atau `WithResponse` saat `recenter`) |
| `0x0F` | `PING` | 2 B | `[seq:u8, 0x0F]` | `WriteWithResponse` |

### Detail Konstanta Payload

#### `MOUSE_BUTTON` (`0x02`)
- `btn`: `0` = Left, `1` = Right, `2` = Middle
- `act`: `0` = Click, `1` = Down (Hold/Drag), `2` = Up (Release), `3` = Double-Click

#### `PRESENT_CMD` (`0x04`)
| Nilai | Perintah | Win32 Virtual Key |
| :---: | :--- | :--- |
| `0x01` | Next Slide | `VK_RIGHT` |
| `0x02` | Previous Slide | `VK_LEFT` |
| `0x03` | Start Slideshow | `VK_F5` |
| `0x04` | Start From Current Slide | `VK_SHIFT + VK_F5` |
| `0x05` | Exit Slideshow | `VK_ESCAPE` |
| `0x06` | Black Screen Toggle | `VK_B` |

#### `MEDIA_CMD` (`0x05`)
| Nilai | Perintah | Win32 Virtual Key |
| :---: | :--- | :--- |
| `0x01` | Play / Pause | `VK_MEDIA_PLAY_PAUSE` |
| `0x02` | Next Track | `VK_MEDIA_NEXT_TRACK` |
| `0x03` | Previous Track | `VK_MEDIA_PREV_TRACK` |
| `0x04` | Volume Up | `VK_VOLUME_UP` |
| `0x05` | Volume Down | `VK_VOLUME_DOWN` |
| `0x06` | Mute Toggle | `VK_VOLUME_MUTE` |

#### `GYRO_DELTA` (`0x06`)
- `yawDps10`: Kecepatan sudut horizontal (derajat/detik × 10) setelah dikurangi bias kalibrasi di jam.
- `pitchDps10`: Kecepatan sudut vertikal (derajat/detik × 10) setelah dikurangi bias kalibrasi di jam.
- `flags`: Bit `0` (`0x01`) = `RECENTER` (mereset filter EMA dan akumulator sub-piksel di PC).

#### `IMU_6DOF` (`0x07`) — VR Motion Tracker (6-DoF / 9-DoF + Compass)
- `ax, ay, az` (`int16 LE`): Pembacaan `Accelerometer` mentah dalam $\text{cm/s}^2$ ($1g \approx 981$).
- `gx10, gy10, gz10` (`int16 LE`): Pembacaan `Gyroscope` terkalibrasi bias dalam $\text{DPS} \times 10$.
- `dtMs` (`uint8`): Selang waktu sejak paket sebelumnya (`1..255` ms) untuk integrasi filter **Madgwick AHRS** di PC.
- `flags` (`uint8`): Bit `0` (`0x01`) = `RESET YAW / RECENTER`; Bit `1` (`0x02`) = `COMPASS_VALID` (2 byte tambahan menyusul).
- `heading10` (`uint16 LE`, opsional byte 16–17): Arah kompas terkalibrasi searah jarum jam dari Utara (`0..3600` = `0.0°–360.0°`) untuk **Compass Yaw Lock** anti-drift.

---

## 4. Jembatan UDP VR di PC (`pc-server/src/VrBridges.cs`)

- **SlimeVR (`127.0.0.1:6969`, Big-Endian):** Mengirim `PACKET_HANDSHAKE (3)` (protocol v17), `PACKET_SENSOR_INFO (15)`, `PACKET_ROTATION_DATA (17)` (31 byte, quaternion `x, y, z, w`), `PACKET_ACCEL (4)` (25 byte, akselerasi linear tanpa gravitasi), `PACKET_HEARTBEAT (0)`, serta membalas `PACKET_PING_PONG (10)`.
- **OpenTrack (`127.0.0.1:4242`, Little-Endian):** Mengirim paket tetap 48 byte berisi 6 `double` (`0, 0, 0, yawDeg, pitchDeg, rollDeg`).

---

## 3. Pipeline Pengolahan Gyro Air Mouse

1. **Di Jam (`watch-app/page/gyro.js`):**
   - `Gyroscope` dijalankan pada `FREQ_MODE_HIGH`.
   - 20 sampel awal saat diam dipakai menghitung rata-rata bias `(biasX, biasY, biasZ)`.
   - Sampel dikurangi bias, dipetakan sesuai orientasi pergelangan kiri/kanan (`L-WR` / `R-WR`), lalu di-throttle tiap ~28 ms ke PC.
2. **Di PC (`pc-server/src/GyroProcessor.cs`):**
   - **Deadzone (±3.5 DPS default):** Mengeliminasi tremor halus saat tangan diam.
   - **EMA Low-Pass Filter ($\alpha = 0.45$):** Meredam jitter sensor.
   - **Kurva Akselerasi Non-Linear:** Gerakan halus tetap presisi untuk klik tombol kecil; ayunan cepat memindahkan kursor melintasi layar.
   - **Akumulator Sub-Piksel:** Menyimpan pecahan piksel antar frame agar tidak hilang akibat pembulatan integer.
