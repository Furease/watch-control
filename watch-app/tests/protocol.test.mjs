import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const __dirname = path.dirname(fileURLToPath(import.meta.url))
const utilsDir = path.resolve(__dirname, '..', 'utils')

function toDataUrl(source) {
  return 'data:text/javascript;base64,' + Buffer.from(source, 'utf8').toString('base64')
}

const constantsSrc = fs.readFileSync(path.join(utilsDir, 'constants.js'), 'utf8')
const constantsUrl = toDataUrl(constantsSrc)
const protocolSrc = fs
  .readFileSync(path.join(utilsDir, 'protocol.js'), 'utf8')
  .replace(/from\s+['"]\.\/constants\.js['"]/, `from '${constantsUrl}'`)
const protocolUrl = toDataUrl(protocolSrc)

const {
  OPCODE,
  MOUSE_BTN,
  MOUSE_ACT,
  PRESENT_CMD,
  MEDIA_CMD,
} = await import(constantsUrl)

const {
  nextSeq,
  encodeMouseMove,
  encodeMouseButton,
  encodeMouseScroll,
  encodePresentCmd,
  encodeMediaCmd,
  encodeGyroDelta,
  encodeImu6Dof,
  encodePing,
  computeTouchDelta,
  mapGyroToAirMouse,
  WristFlickDetector,
  abToMac,
  macToAb,
  buildGattProfileObject,
} = await import(protocolUrl)

test('nextSeq wraps cleanly from 255 to 0', () => {
  assert.equal(nextSeq(0), 1)
  assert.equal(nextSeq(254), 255)
  assert.equal(nextSeq(255), 0)
})

test('encodeMouseMove matches PC Protocol.cs little-endian int16 bytes', () => {
  // Matches pc-server/src/Tests.cs: seq=42, dx=-15 (0xF1 0xFF), dy=320 (0x40 0x01)
  const pkt = encodeMouseMove(42, -15, 320)
  assert.deepEqual(Array.from(pkt), [42, OPCODE.MOUSE_MOVE, 0xf1, 0xff, 0x40, 0x01])
})

test('encodeMouseButton encodes button and action', () => {
  const pkt = encodeMouseButton(7, MOUSE_BTN.RIGHT, MOUSE_ACT.DOUBLE_CLICK)
  assert.deepEqual(Array.from(pkt), [7, OPCODE.MOUSE_BUTTON, 1, 3])
})

test('encodeMouseScroll encodes vertical and horizontal wheel deltas', () => {
  // v=-120 (0x88 0xFF), h=60 (0x3C 0x00)
  const pkt = encodeMouseScroll(99, -120, 60)
  assert.deepEqual(Array.from(pkt), [99, OPCODE.MOUSE_SCROLL, 0x88, 0xff, 0x3c, 0x00])
})

test('encodePresentCmd & encodeMediaCmd match opcodes', () => {
  assert.deepEqual(
    Array.from(encodePresentCmd(1, PRESENT_CMD.BLACK_SCREEN)),
    [1, OPCODE.PRESENT_CMD, 0x06]
  )
  assert.deepEqual(
    Array.from(encodeMediaCmd(2, MEDIA_CMD.VOL_UP)),
    [2, OPCODE.MEDIA_CMD, 0x04]
  )
})

test('encodeGyroDelta scales DPS by 10 and sets recenter bit', () => {
  // yaw=-25.5 (-255 -> 0x01 0xFF), pitch=12.0 (120 -> 0x78 0x00), recenter=false
  const pkt = encodeGyroDelta(10, -25.5, 12.0, false)
  assert.deepEqual(Array.from(pkt), [10, OPCODE.GYRO_DELTA, 0x01, 0xff, 0x78, 0x00, 0x00])

  const recenter = encodeGyroDelta(11, 0, 0, true)
  assert.deepEqual(Array.from(recenter), [11, OPCODE.GYRO_DELTA, 0, 0, 0, 0, 1])
})

test('encodePing creates 2-byte ping frame', () => {
  assert.deepEqual(Array.from(encodePing(11)), [11, OPCODE.PING])
})

test('encodeImu6Dof matches PC Protocol.cs 16-byte & 18-byte (+Compass) layouts', () => {
  // 16-byte without compass
  const pkt16 = encodeImu6Dof(12, -100, 250, 981, -15.5, 42.0, 90.0, 25, true)
  assert.deepEqual(Array.from(pkt16), [
    12,
    OPCODE.IMU_6DOF,
    0x9c, 0xff,
    0xfa, 0x00,
    0xd5, 0x03,
    0x65, 0xff,
    0xa4, 0x01,
    0x84, 0x03,
    25,
    0x01,
  ])

  // 18-byte with calibrated compass 142.5 deg (1425 = 0x0591 -> 91 05) and flag 0x02
  const pkt18 = encodeImu6Dof(15, 0, 0, 981, 0, 0, 0, 25, false, 142.5)
  assert.deepEqual(Array.from(pkt18), [
    15,
    OPCODE.IMU_6DOF,
    0x00, 0x00,
    0x00, 0x00,
    0xd5, 0x03,
    0x00, 0x00,
    0x00, 0x00,
    0x00, 0x00,
    25,
    0x02,
    0x91, 0x05,
  ])
})

test('computeTouchDelta scales and accelerates movement', () => {
  const slow = computeTouchDelta(100, 100, 104, 98, 1.0)
  assert.equal(slow.dx, 4)
  assert.equal(slow.dy, -2)

  const fast = computeTouchDelta(100, 100, 130, 100, 1.0)
  assert.ok(fast.dx > 30, 'Fast swipe should apply mild acceleration')
})

test('mapGyroToAirMouse uses arm raise/lower (Y) and swing (Z), ignoring wrist twist (X)', () => {
  // Raising arm on left wrist -> cy < 0 -> pitchDps < 0 (cursor up); swinging right -> cz < 0 -> yawDps > 0 (cursor right)
  const left = mapGyroToAirMouse({ x: 99, y: -12, z: -20 }, { x: 0, y: -2, z: 0 }, 1.0, false)
  assert.equal(left.yawDps, 20)
  assert.equal(left.pitchDps, -10)

  // Right wrist flips Y pitch sign while keeping Z horizontal yaw consistent
  const right = mapGyroToAirMouse({ x: 99, y: -12, z: -20 }, { x: 0, y: -2, z: 0 }, 1.0, true)
  assert.equal(right.yawDps, 20)
  assert.equal(right.pitchDps, 10)
})

test('WristFlickDetector fires left/right click, freezes cursor, and blocks rebound triggers', () => {
  const det = new WristFlickDetector()
  const bias = { x: 2, y: 0, z: 0 }

  // Normal gentle movement does not freeze or click
  let r = det.update({ x: 20 }, bias, 1000, false)
  assert.equal(r.click, null)
  assert.equal(r.freezeCursor, false)

  // Starting a twist freezes cursor early
  r = det.update({ x: -95 }, bias, 1030, false)
  assert.equal(r.click, null)
  assert.equal(r.freezeCursor, true)

  // Sharp flick left triggers left click & freezes cursor
  r = det.update({ x: -190 }, bias, 1060, false)
  assert.equal(r.click, 'left')
  assert.equal(r.freezeCursor, true)

  // Strong rebound right 120ms later MUST NOT trigger right click
  r = det.update({ x: 210 }, bias, 1180, false)
  assert.equal(r.click, null)
  assert.equal(r.freezeCursor, true)

  // Still locked out until cooldown expires AND wrist settles to neutral
  r = det.update({ x: 200 }, bias, 1600, false)
  assert.equal(r.click, null)

  // Return to neutral re-arms detector
  r = det.update({ x: 10 }, bias, 1620, false)
  assert.equal(r.click, null)
  assert.equal(r.freezeCursor, false)

  // Flick right now cleanly fires right click
  r = det.update({ x: 200 }, bias, 1660, false)
  assert.equal(r.click, 'right')
  assert.equal(r.freezeCursor, true)

  // Right-wrist wearing flips X roll direction cleanly
  const detRight = new WristFlickDetector()
  r = detRight.update({ x: 200 }, bias, 2000, true)
  assert.equal(r.click, 'left')
})

test('macToAb and abToMac round-trip cleanly and reject invalid MACs', () => {
  const ab = macToAb('a8:93:4a:12:34:f6')
  assert.ok(ab instanceof ArrayBuffer)
  assert.equal(ab.byteLength, 6)
  assert.equal(abToMac(ab), 'A8:93:4A:12:34:F6')
  assert.equal(macToAb('invalid-mac'), null)
})

test('buildGattProfileObject builds unpaired profile matching Windows GATT server UUIDs', () => {
  const prof = buildGattProfileObject(1, 'A8:93:4A:12:34:F6', 'MyPC')
  assert.equal(prof.pair, false)
  assert.equal(prof.id, 1)
  assert.equal(prof.dev.byteLength, 6)
  const svc = prof.list[0].list[0]
  assert.equal(svc.uuid, '7a657070-5743-4f4e-5452-4f4c00000001')
  assert.equal(svc.list[0].uuid, '7a657070-5743-4f4e-5452-4f4c00000002')
  assert.equal(svc.list[1].uuid, '7a657070-5743-4f4e-5452-4f4c00000003')
})
