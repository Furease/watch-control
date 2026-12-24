import { OPCODE, BLE_UUIDS } from './constants.js'

export function clampInt16(val) {
  const rounded = Math.round(val)
  if (rounded > 32767) return 32767
  if (rounded < -32768) return -32768
  return rounded
}

export function writeInt16LE(buf, offset, val) {
  const clamped = clampInt16(val)
  const unsigned = clamped < 0 ? 0x10000 + clamped : clamped
  buf[offset] = unsigned & 0xff
  buf[offset + 1] = (unsigned >> 8) & 0xff
}

export function nextSeq(current) {
  return ((current + 1) & 0xff)
}

export function encodeMouseMove(seq, dx, dy) {
  const buf = new Uint8Array(6)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.MOUSE_MOVE
  writeInt16LE(buf, 2, dx)
  writeInt16LE(buf, 4, dy)
  return buf
}

export function encodeMouseButton(seq, button, action) {
  const buf = new Uint8Array(4)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.MOUSE_BUTTON
  buf[2] = button & 0xff
  buf[3] = action & 0xff
  return buf
}

export function encodeMouseScroll(seq, vertical, horizontal = 0) {
  const buf = new Uint8Array(6)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.MOUSE_SCROLL
  writeInt16LE(buf, 2, vertical)
  writeInt16LE(buf, 4, horizontal)
  return buf
}

export function encodePresentCmd(seq, cmd) {
  const buf = new Uint8Array(3)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.PRESENT_CMD
  buf[2] = cmd & 0xff
  return buf
}

export function encodeMediaCmd(seq, cmd) {
  const buf = new Uint8Array(3)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.MEDIA_CMD
  buf[2] = cmd & 0xff
  return buf
}

export function encodeGyroDelta(seq, yawDps, pitchDps, recenter = false) {
  const buf = new Uint8Array(7)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.GYRO_DELTA
  writeInt16LE(buf, 2, yawDps * 10)
  writeInt16LE(buf, 4, pitchDps * 10)
  buf[6] = recenter ? 0x01 : 0x00
  return buf
}

/**
 * Encodes a 16-byte (6-DoF) or 18-byte (9-DoF with Compass heading) IMU packet
 * matching pc-server/src/Protocol.cs WatchOpcode.Imu6Dof (0x07).
 * Pass compassHeadingDeg in [0..360] when calibrated, or null/negative when unavailable.
 */
export function encodeImu6Dof(
  seq,
  ax,
  ay,
  az,
  gxDps,
  gyDps,
  gzDps,
  dtMs,
  recenter = false,
  compassHeadingDeg = null
) {
  const hasCompass =
    typeof compassHeadingDeg === 'number' &&
    !isNaN(compassHeadingDeg) &&
    compassHeadingDeg >= 0 &&
    compassHeadingDeg <= 360

  const buf = new Uint8Array(hasCompass ? 18 : 16)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.IMU_6DOF
  writeInt16LE(buf, 2, ax)
  writeInt16LE(buf, 4, ay)
  writeInt16LE(buf, 6, az)
  writeInt16LE(buf, 8, gxDps * 10)
  writeInt16LE(buf, 10, gyDps * 10)
  writeInt16LE(buf, 12, gzDps * 10)
  const clampedDt = Math.max(1, Math.min(255, Math.round(dtMs || 25)))
  buf[14] = clampedDt & 0xff
  buf[15] = (recenter ? 0x01 : 0x00) | (hasCompass ? 0x02 : 0x00)

  if (hasCompass) {
    const h10 = Math.max(0, Math.min(3600, Math.round(compassHeadingDeg * 10)))
    buf[16] = h10 & 0xff
    buf[17] = (h10 >> 8) & 0xff
  }
  return buf
}

export function encodePing(seq) {
  const buf = new Uint8Array(2)
  buf[0] = seq & 0xff
  buf[1] = OPCODE.PING
  return buf
}

/**
 * Computes scaled relative touchpad delta from raw touch coordinates.
 */
export function computeTouchDelta(prevX, prevY, curX, curY, sensitivity = 1.5) {
  const rawDx = curX - prevX
  const rawDy = curY - prevY
  const dist = Math.sqrt(rawDx * rawDx + rawDy * rawDy)
  // Mild pointer acceleration for quicker cross-screen swipes on small round screen
  const accel = dist > 18 ? 1.55 : dist > 8 ? 1.2 : 1.0
  return {
    dx: Math.round(rawDx * sensitivity * accel),
    dy: Math.round(rawDy * sensitivity * accel),
    rawDist: dist,
  }
}

/**
 * Maps 3-axis watch gyroscope readings (DPS) to cursor yaw/pitch angular velocities
 * after subtracting stationary calibration bias.
 * Zepp OS right-handed watch frame (+X = 3 o'clock, +Y = 12 o'clock, +Z = out of screen):
 *   - Swinging forearm left/right -> Z-axis angular velocity maps to horizontal cursor (-cz)
 *   - Raising/lowering forearm up/down -> Y-axis angular velocity maps to vertical cursor (+cy on left wrist)
 *   - Twisting/rolling wrist (X-axis) is intentionally ignored.
 * On right wrist, the watch sits rotated 180 deg along the forearm (+Y flips, while +Z still points up).
 */
export function mapGyroToAirMouse(sample, bias, sensitivity = 1.5, rightWrist = false) {
  const cy = (sample.y || 0) - (bias.y || 0)
  const cz = (sample.z || 0) - (bias.z || 0)

  const yawDps = -cz * sensitivity
  const pitchDps = (rightWrist ? -cy : cy) * sensitivity

  return {
    yawDps,
    pitchDps,
  }
}

/**
 * Detects intentional wrist-twist flicks on the watch X-axis (pronation/supination)
 * to trigger Left Click (flick left) and Right Click (flick right) while:
 *  - Freezing cursor motion while wrist is twisting so the pointer stays steady on target
 *  - Suppressing opposite-direction rebound swings via cooldown + neutral re-arm
 */
export class WristFlickDetector {
  constructor(opts = {}) {
    this.triggerDps = opts.triggerDps || 165
    this.freezeDps = opts.freezeDps || 75
    this.neutralDps = opts.neutralDps || 45
    this.lockoutMs = opts.lockoutMs || 480
    this.postClickFreezeMs = opts.postClickFreezeMs || 180
    this.reset()
  }

  reset() {
    this.lastTriggerMs = -10000
    this.needsNeutral = false
  }

  /**
   * Evaluates one raw gyroscope sample against calibration bias.
   * Returns { click: 'left' | 'right' | null, freezeCursor: boolean }.
   */
  update(sample, bias, nowMs, rightWrist = false) {
    const cx = (sample.x || 0) - (bias.x || 0)
    // Left wrist: +X points toward fingers -> rolling watch glass right is +cx, left is -cx.
    // Right wrist: +X points toward elbow -> sign flips.
    const rollDps = rightWrist ? -cx : cx
    const absRoll = Math.abs(rollDps)
    const elapsed = nowMs - this.lastTriggerMs

    let click = null

    if (this.needsNeutral) {
      if (elapsed >= this.lockoutMs && absRoll <= this.neutralDps) {
        this.needsNeutral = false
      }
    } else if (elapsed >= this.lockoutMs) {
      if (rollDps <= -this.triggerDps) {
        click = 'left'
        this.lastTriggerMs = nowMs
        this.needsNeutral = true
      } else if (rollDps >= this.triggerDps) {
        click = 'right'
        this.lastTriggerMs = nowMs
        this.needsNeutral = true
      }
    }

    const inPostClickFreeze = (nowMs - this.lastTriggerMs) < this.postClickFreezeMs
    const freezeCursor = Boolean(click) || inPostClickFreeze || absRoll >= this.freezeDps

    return { click, freezeCursor }
  }
}

export function abToMac(ab) {
  if (!ab) return ''
  const bytes = ab instanceof Uint8Array ? ab : new Uint8Array(ab)
  if (bytes.length !== 6) return ''
  const parts = []
  for (let i = 0; i < 6; i++) {
    parts.push(bytes[i].toString(16).padStart(2, '0').toUpperCase())
  }
  return parts.join(':')
}

export function macToAb(mac) {
  if (typeof mac !== 'string') return null
  const clean = mac.trim().replace(/-/g, ':')
  if (!/^[0-9A-Fa-f]{2}(:[0-9A-Fa-f]{2}){5}$/.test(clean)) return null
  const parts = clean.split(':')
  const bytes = new Uint8Array(6)
  for (let i = 0; i < 6; i++) {
    bytes[i] = parseInt(parts[i], 16)
  }
  return bytes.buffer
}

/**
 * Builds the native @zos/ble mstBuildProfile object for WatchControl Windows GATT Server.
 * Uses pair: false so Windows GattProtectionLevel.Plain accepts connections without a PIN popup.
 */
export function buildGattProfileObject(connectId, mac, name = 'WatchControlPC') {
  return {
    pair: false,
    id: connectId,
    profile: name || 'WatchControlPC',
    dev: macToAb(mac),
    len: 1,
    list: [
      {
        uuid: true,
        size: 1,
        len: 1,
        list: [
          {
            uuid: BLE_UUIDS.SERVICE,
            permission: 0,
            len1: 2,
            len2: 2,
            list: [
              {
                uuid: BLE_UUIDS.CMD_CHAR,
                permission: 32,
                desc: 0,
                len: 0,
              },
              {
                uuid: BLE_UUIDS.STATUS_CHAR,
                permission: 32,
                desc: 1,
                len: 1,
                list: [
                  {
                    uuid: BLE_UUIDS.CCCD,
                    permission: 32,
                  },
                ],
              },
            ],
          },
        ],
      },
    ],
  }
}
