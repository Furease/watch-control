/**
 * Generates 4x supersampled (anti-aliased) industrial watch icons for Amazfit Active 2 Round (466x466).
 * Pure Node.js (zero external image dependencies).
 */
const fs = require('fs')
const path = require('path')
const zlib = require('zlib')

const ASSETS_DIR = path.resolve(__dirname, '..', 'assets', 'active2-round')
const ICONS_DIR = path.join(ASSETS_DIR, 'icons')

fs.mkdirSync(ICONS_DIR, { recursive: true })

// --- Minimal PNG encoder ---
function crc32(buf) {
  let c = 0xffffffff
  for (let i = 0; i < buf.length; i++) {
    c ^= buf[i]
    for (let k = 0; k < 8; k++) c = (c >>> 1) ^ (0xedb88320 & -(c & 1))
  }
  return (c ^ 0xffffffff) >>> 0
}

function pngChunk(type, data) {
  const len = Buffer.alloc(4)
  len.writeUInt32BE(data.length, 0)
  const tb = Buffer.from(type)
  const cb = Buffer.alloc(4)
  cb.writeUInt32BE(crc32(Buffer.concat([tb, data])), 0)
  return Buffer.concat([len, tb, data, cb])
}

function writePng(filePath, w, h, rgba) {
  const raw = Buffer.alloc((w * 4 + 1) * h)
  for (let y = 0; y < h; y++) {
    const rowStart = y * (w * 4 + 1)
    raw[rowStart] = 0
    rgba.copy(raw, rowStart + 1, y * w * 4, (y + 1) * w * 4)
  }
  const ihdr = Buffer.alloc(13)
  ihdr.writeUInt32BE(w, 0)
  ihdr.writeUInt32BE(h, 4)
  ihdr[8] = 8
  ihdr[9] = 6
  const png = Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    pngChunk('IHDR', ihdr),
    pngChunk('IDAT', zlib.deflateSync(raw, { level: 9 })),
    pngChunk('IEND', Buffer.alloc(0)),
  ])
  fs.writeFileSync(filePath, png)
}

// --- 2D Signed Distance Field primitives ---
function sdCircle(px, py, cx, cy, r) {
  return Math.hypot(px - cx, py - cy) - r
}

function sdRing(px, py, cx, cy, r, halfStroke) {
  return Math.abs(Math.hypot(px - cx, py - cy) - r) - halfStroke
}

function sdSegment(px, py, ax, ay, bx, by, halfStroke) {
  const pax = px - ax
  const pay = py - ay
  const bax = bx - ax
  const bay = by - ay
  const denom = bax * bax + bay * bay || 1e-9
  const h = Math.max(0, Math.min(1, (pax * bax + pay * bay) / denom))
  return Math.hypot(pax - bax * h, pay - bay * h) - halfStroke
}

function sdRoundBox(px, py, cx, cy, bx, by, r) {
  const qx = Math.abs(px - cx) - bx + r
  const qy = Math.abs(py - cy) - by + r
  return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0) - r
}

function sdTriangle(px, py, ax, ay, bx, by, cx, cy) {
  const e0x = bx - ax, e0y = by - ay
  const e1x = cx - bx, e1y = cy - by
  const e2x = ax - cx, e2y = ay - cy
  const v0x = px - ax, v0y = py - ay
  const v1x = px - bx, v1y = py - by
  const v2x = px - cx, v2y = py - cy

  const pq0x = v0x - e0x * Math.max(0, Math.min(1, (v0x * e0x + v0y * e0y) / (e0x * e0x + e0y * e0y)))
  const pq0y = v0y - e0y * Math.max(0, Math.min(1, (v0x * e0x + v0y * e0y) / (e0x * e0x + e0y * e0y)))
  const pq1x = v1x - e1x * Math.max(0, Math.min(1, (v1x * e1x + v1y * e1y) / (e1x * e1x + e1y * e1y)))
  const pq1y = v1y - e1y * Math.max(0, Math.min(1, (v1x * e1x + v1y * e1y) / (e1x * e1x + e1y * e1y)))
  const pq2x = v2x - e2x * Math.max(0, Math.min(1, (v2x * e2x + v2y * e2y) / (e2x * e2x + e2y * e2y)))
  const pq2y = v2y - e2y * Math.max(0, Math.min(1, (v2x * e2x + v2y * e2y) / (e2x * e2x + e2y * e2y)))

  const s = Math.sign(e0x * e2y - e0y * e2x)
  const d0 = Math.min(
    pq0x * pq0x + pq0y * pq0y,
    pq1x * pq1x + pq1y * pq1y,
    pq2x * pq2x + pq2y * pq2y
  )
  const c0 = Math.min(
    s * (v0x * e0y - v0y * e0x),
    s * (v1x * e1y - v1y * e1x),
    s * (v2x * e2y - v2y * e2x)
  )
  return -Math.sqrt(d0) * Math.sign(c0)
}

function sdArc(px, py, cx, cy, r, a0Deg, a1Deg, halfStroke) {
  const dx = px - cx
  const dy = py - cy
  let ang = (Math.atan2(dy, dx) * 180) / Math.PI
  while (ang < a0Deg) ang += 360
  if (ang <= a1Deg) {
    return Math.abs(Math.hypot(dx, dy) - r) - halfStroke
  }
  const r0 = (a0Deg * Math.PI) / 180
  const r1 = (a1Deg * Math.PI) / 180
  const d0 = Math.hypot(dx - Math.cos(r0) * r, dy - Math.sin(r0) * r)
  const d1 = Math.hypot(dx - Math.cos(r1) * r, dy - Math.sin(r1) * r)
  return Math.min(d0, d1) - halfStroke
}

// Render helper with 4x4 MSAA supersampling & alpha compositing
function renderCanvas(w, h, drawPixel) {
  const out = Buffer.alloc(w * h * 4)
  const SS = 4
  const invSS = 1 / SS
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      let rAcc = 0, gAcc = 0, bAcc = 0, aAcc = 0
      for (let sy = 0; sy < SS; sy++) {
        for (let sx = 0; sx < SS; sx++) {
          const px = x + (sx + 0.5) * invSS
          const py = y + (sy + 0.5) * invSS
          const col = drawPixel(px, py)
          if (col && col[3] > 0) {
            const a = col[3] / 255
            rAcc += col[0] * a
            gAcc += col[1] * a
            bAcc += col[2] * a
            aAcc += a
          }
        }
      }
      const samples = SS * SS
      const alpha = aAcc / samples
      const idx = (y * w + x) * 4
      if (alpha > 0.001) {
        out[idx] = Math.min(255, Math.round(rAcc / aAcc))
        out[idx + 1] = Math.min(255, Math.round(gAcc / aAcc))
        out[idx + 2] = Math.min(255, Math.round(bAcc / aAcc))
        out[idx + 3] = Math.min(255, Math.round(alpha * 255))
      }
    }
  }
  return out
}

function layer(layers) {
  return (px, py) => {
    let r = 0, g = 0, b = 0, a = 0
    for (let i = 0; i < layers.length; i++) {
      const [sdfFn, col] = layers[i]
      const d = sdfFn(px, py)
      if (d <= 0) {
        const sa = col[3] / 255
        r = col[0] * sa + r * (1 - sa)
        g = col[1] * sa + g * (1 - sa)
        b = col[2] * sa + b * (1 - sa)
        a = sa + a * (1 - sa)
      }
    }
    return [r, g, b, Math.round(a * 255)]
  }
}

const INK = [245, 245, 247, 255]
const INK_SOFT = [209, 209, 214, 255]
const INK_DIM = [142, 142, 147, 255]
const ORANGE = [255, 92, 0, 255]
const OBSIDIAN = [18, 18, 21, 255]
const RING_DARK = [46, 46, 53, 255]
const RING_SUB = [34, 34, 40, 255]

// 1. App Icon (124x124) — Braun/Industrial matte obsidian dial with precision reticle & orange 12h pip
writePng(
  path.join(ASSETS_DIR, 'icon.png'),
  124,
  124,
  renderCanvas(
    124,
    124,
    layer([
      [(x, y) => sdCircle(x, y, 62, 62, 60), OBSIDIAN],
      [(x, y) => sdRing(x, y, 62, 62, 58.5, 1.3), RING_DARK],
      [(x, y) => sdRing(x, y, 62, 62, 41, 0.9), RING_SUB],
      // Minimalist geometric cursor arrow pointing up-left inside gimbal
      [(x, y) => sdTriangle(x, y, 47, 42, 79, 58, 56, 79), INK],
      [(x, y) => sdTriangle(x, y, 62, 64, 79, 58, 56, 79), OBSIDIAN],
      [(x, y) => sdSegment(x, y, 61, 63, 74, 76, 3.0), INK],
      // Single Braun-style Signal Orange pip at 12 o'clock
      [(x, y) => sdCircle(x, y, 62, 19, 3.8), ORANGE],
    ])
  )
)

// 2. Touchpad icon (44x44)
writePng(
  path.join(ICONS_DIR, 'touchpad.png'),
  44,
  44,
  renderCanvas(
    44,
    44,
    layer([
      [(x, y) => Math.abs(sdRoundBox(x, y, 22, 22, 15.5, 13.5, 4.5)) - 1.15, INK],
      [(x, y) => sdSegment(x, y, 7.5, 29, 36.5, 29, 0.9), INK_DIM],
      [(x, y) => sdSegment(x, y, 22, 29.5, 22, 35, 0.9), INK_DIM],
      [(x, y) => sdCircle(x, y, 22, 19, 2.7), ORANGE],
    ])
  )
)

// 3. Gyro icon (44x44)
writePng(
  path.join(ICONS_DIR, 'gyro.png'),
  44,
  44,
  renderCanvas(
    44,
    44,
    layer([
      [(x, y) => sdRing(x, y, 22, 22, 13.5, 1.15), INK],
      [(x, y) => sdSegment(x, y, 22, 4, 22, 10, 1.1), INK],
      [(x, y) => sdSegment(x, y, 22, 34, 22, 40, 1.1), INK],
      [(x, y) => sdSegment(x, y, 4, 22, 10, 22, 1.1), INK],
      [(x, y) => sdSegment(x, y, 34, 22, 40, 22, 1.1), INK],
      [(x, y) => sdCircle(x, y, 22, 22, 3.2), ORANGE],
    ])
  )
)

// 4. Slides icon (44x44)
writePng(
  path.join(ICONS_DIR, 'slides.png'),
  44,
  44,
  renderCanvas(
    44,
    44,
    layer([
      [(x, y) => Math.abs(sdRoundBox(x, y, 22, 18.5, 16, 11, 3.5)) - 1.15, INK],
      [(x, y) => sdSegment(x, y, 22, 30, 22, 36.5, 1.15), INK_DIM],
      [(x, y) => sdSegment(x, y, 14.5, 36.5, 29.5, 36.5, 1.15), INK_DIM],
      [(x, y) => sdTriangle(x, y, 18.5, 13.5, 28, 18.5, 18.5, 23.5), ORANGE],
    ])
  )
)

// 5. Media icon (44x44)
writePng(
  path.join(ICONS_DIR, 'media.png'),
  44,
  44,
  renderCanvas(
    44,
    44,
    layer([
      [(x, y) => sdSegment(x, y, 10, 17, 10, 27, 1.6), INK_DIM],
      [(x, y) => sdSegment(x, y, 16, 11, 16, 33, 1.6), INK],
      [(x, y) => sdSegment(x, y, 22, 7.5, 22, 36.5, 1.6), ORANGE],
      [(x, y) => sdSegment(x, y, 28, 13, 28, 31, 1.6), INK],
      [(x, y) => sdSegment(x, y, 34, 18, 34, 26, 1.6), INK_DIM],
    ])
  )
)

// 6. Back chevron (24x24)
writePng(
  path.join(ICONS_DIR, 'back.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdSegment(x, y, 15, 5.5, 8.5, 12, 1.35), INK_SOFT],
      [(x, y) => sdSegment(x, y, 8.5, 12, 15, 18.5, 1.35), INK_SOFT],
    ])
  )
)

// 7. Bluetooth rune (26x26)
writePng(
  path.join(ICONS_DIR, 'bt.png'),
  26,
  26,
  renderCanvas(
    26,
    26,
    layer([
      [(x, y) => sdSegment(x, y, 13, 4, 13, 22, 1.15), INK],
      [(x, y) => sdSegment(x, y, 13, 4, 19, 8.8, 1.15), INK],
      [(x, y) => sdSegment(x, y, 19, 8.8, 7.5, 17.5, 1.15), INK],
      [(x, y) => sdSegment(x, y, 7.5, 8.5, 19, 17.2, 1.15), INK],
      [(x, y) => sdSegment(x, y, 19, 17.2, 13, 22, 1.15), INK],
    ])
  )
)

// 8. Disconnect / Power (24x24)
writePng(
  path.join(ICONS_DIR, 'power.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdArc(x, y, 12, 13, 7.2, -50, 230, 1.25), INK_SOFT],
      [(x, y) => sdSegment(x, y, 12, 4.5, 12, 12, 1.25), ORANGE],
    ])
  )
)

// 9. Scroll (24x24)
writePng(
  path.join(ICONS_DIR, 'scroll.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdSegment(x, y, 8, 8.5, 12, 4.5, 1.2), INK],
      [(x, y) => sdSegment(x, y, 12, 4.5, 16, 8.5, 1.2), INK],
      [(x, y) => sdSegment(x, y, 12, 5.5, 12, 18.5, 1.1), INK],
      [(x, y) => sdSegment(x, y, 8, 15.5, 12, 19.5, 1.2), INK],
      [(x, y) => sdSegment(x, y, 12, 19.5, 16, 15.5, 1.2), INK],
    ])
  )
)

// 10. Drag Lock (24x24)
writePng(
  path.join(ICONS_DIR, 'drag.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdRing(x, y, 12, 12, 7.5, 1.2), INK],
      [(x, y) => sdCircle(x, y, 12, 12, 3.0), INK],
    ])
  )
)

// 11. Recenter reticle (28x28)
writePng(
  path.join(ICONS_DIR, 'recenter.png'),
  28,
  28,
  renderCanvas(
    28,
    28,
    layer([
      [(x, y) => sdRing(x, y, 14, 14, 7.5, 1.15), INK],
      [(x, y) => sdSegment(x, y, 14, 3, 14, 7, 1.1), INK],
      [(x, y) => sdSegment(x, y, 14, 21, 14, 25, 1.1), INK],
      [(x, y) => sdSegment(x, y, 3, 14, 7, 14, 1.1), INK],
      [(x, y) => sdSegment(x, y, 21, 14, 25, 14, 1.1), INK],
      [(x, y) => sdCircle(x, y, 14, 14, 2.2), ORANGE],
    ])
  )
)

// 12. Media Previous (30x30)
writePng(
  path.join(ICONS_DIR, 'prev.png'),
  30,
  30,
  renderCanvas(
    30,
    30,
    layer([
      [(x, y) => sdSegment(x, y, 8.5, 8.5, 8.5, 21.5, 1.6), INK],
      [(x, y) => sdTriangle(x, y, 22, 8, 22, 22, 11.5, 15), INK],
    ])
  )
)

// 13. Media Next (30x30)
writePng(
  path.join(ICONS_DIR, 'next.png'),
  30,
  30,
  renderCanvas(
    30,
    30,
    layer([
      [(x, y) => sdTriangle(x, y, 8, 8, 8, 22, 18.5, 15), INK],
      [(x, y) => sdSegment(x, y, 21.5, 8.5, 21.5, 21.5, 1.6), INK],
    ])
  )
)

// 14. Play / Pause combined (48x48)
writePng(
  path.join(ICONS_DIR, 'play_pause.png'),
  48,
  48,
  renderCanvas(
    48,
    48,
    layer([
      [(x, y) => sdTriangle(x, y, 10, 12, 10, 36, 28, 24), INK],
      [(x, y) => sdSegment(x, y, 32, 14, 32, 34, 2.1), INK],
      [(x, y) => sdSegment(x, y, 38.5, 14, 38.5, 34, 2.1), INK],
    ])
  )
)

// 15. Presenter Left Chevron (36x36)
writePng(
  path.join(ICONS_DIR, 'chev_left.png'),
  36,
  36,
  renderCanvas(
    36,
    36,
    layer([
      [(x, y) => sdSegment(x, y, 23, 8, 12.5, 18, 1.8), INK_SOFT],
      [(x, y) => sdSegment(x, y, 12.5, 18, 23, 28, 1.8), INK_SOFT],
    ])
  )
)

// 16. Presenter Right Chevron (46x46)
writePng(
  path.join(ICONS_DIR, 'chev_right.png'),
  46,
  46,
  renderCanvas(
    46,
    46,
    layer([
      [(x, y) => sdSegment(x, y, 16, 10, 31, 23, 2.3), INK],
      [(x, y) => sdSegment(x, y, 31, 23, 16, 36, 2.3), INK],
    ])
  )
)

// 17. Blank Screen (24x24)
writePng(
  path.join(ICONS_DIR, 'blank.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => Math.abs(sdRoundBox(x, y, 12, 12, 8.5, 6.5, 2.2)) - 1.1, INK_SOFT],
      [(x, y) => sdSegment(x, y, 5, 18, 19, 6, 1.2), ORANGE],
    ])
  )
)

// 18. Laser Pointer (24x24)
writePng(
  path.join(ICONS_DIR, 'pointer.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdCircle(x, y, 12, 12, 3.2), ORANGE],
      [(x, y) => sdSegment(x, y, 12, 3.5, 12, 6.5, 1.05), INK],
      [(x, y) => sdSegment(x, y, 12, 17.5, 12, 20.5, 1.05), INK],
      [(x, y) => sdSegment(x, y, 3.5, 12, 6.5, 12, 1.05), INK],
      [(x, y) => sdSegment(x, y, 17.5, 12, 20.5, 12, 1.05), INK],
    ])
  )
)

// 19. Volume Up (+) (24x24)
writePng(
  path.join(ICONS_DIR, 'vol_up.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdSegment(x, y, 6, 12, 18, 12, 1.4), INK],
      [(x, y) => sdSegment(x, y, 12, 6, 12, 18, 1.4), INK],
    ])
  )
)

// 20. Volume Down (-) (24x24)
writePng(
  path.join(ICONS_DIR, 'vol_down.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdSegment(x, y, 6, 12, 18, 12, 1.4), INK],
    ])
  )
)

// 21. Mute (24x24)
writePng(
  path.join(ICONS_DIR, 'mute.png'),
  24,
  24,
  renderCanvas(
    24,
    24,
    layer([
      [(x, y) => sdRoundBox(x, y, 7.5, 12, 2.5, 3.2, 0.8), INK_SOFT],
      [(x, y) => sdTriangle(x, y, 8.5, 12, 15.5, 6.5, 15.5, 17.5), INK_SOFT],
      [(x, y) => sdSegment(x, y, 5, 19, 19.5, 5, 1.3), ORANGE],
    ])
  )
)

// 22. VR 6-DoF Tracker Cube (44x44) — crisp isometric hexagon cube with orange center sensor node
writePng(
  path.join(ICONS_DIR, 'vr.png'),
  44,
  44,
  renderCanvas(
    44,
    44,
    layer([
      // Outer isometric hexagon edges
      [(x, y) => sdSegment(x, y, 22, 6, 36, 14, 1.2), INK],
      [(x, y) => sdSegment(x, y, 36, 14, 36, 30, 1.2), INK],
      [(x, y) => sdSegment(x, y, 36, 30, 22, 38, 1.2), INK],
      [(x, y) => sdSegment(x, y, 22, 38, 8, 30, 1.2), INK],
      [(x, y) => sdSegment(x, y, 8, 30, 8, 14, 1.2), INK],
      [(x, y) => sdSegment(x, y, 8, 14, 22, 6, 1.2), INK],
      // Inner isometric Y-spokes
      [(x, y) => sdSegment(x, y, 22, 22, 22, 38, 1.05), INK_DIM],
      [(x, y) => sdSegment(x, y, 22, 22, 8, 14, 1.05), INK_DIM],
      [(x, y) => sdSegment(x, y, 22, 22, 36, 14, 1.05), INK_DIM],
      // Signal Orange central IMU core node
      [(x, y) => sdCircle(x, y, 22, 22, 3.4), ORANGE],
    ])
  )
)

const files = fs.readdirSync(ICONS_DIR)
console.log(`Generated icon.png (124x124) + ${files.length} icons in ${ICONS_DIR}`)
