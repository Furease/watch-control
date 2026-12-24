import * as hmBle from '@zos/ble'
import { BLE_UUIDS } from './constants'
import {
  nextSeq,
  encodeMouseMove,
  encodeMouseButton,
  encodeMouseScroll,
  encodePresentCmd,
  encodeMediaCmd,
  encodeGyroDelta,
  encodeImu6Dof,
  encodePing,
  abToMac,
  macToAb,
  buildGattProfileObject,
} from './protocol'

const STREAM_INTERVAL_MS = 28
const IMU_INTERVAL_MS = 32

export class BlePcManager {
  constructor() {
    this.seq = 0
    this.connected = false
    this.connecting = false
    this.scanning = false
    this.connectId = null
    this.profilePid = null
    this.connectedMac = ''
    this.connectedName = ''
    this.lastError = ''
    this.lastFastSendMs = 0
    this.scanTimer = null
    this.statusListeners = []
  }

  _nextSeq() {
    this.seq = nextSeq(this.seq)
    return this.seq
  }

  addStatusListener(fn) {
    if (typeof fn === 'function' && this.statusListeners.indexOf(fn) === -1) {
      this.statusListeners.push(fn)
    }
  }

  removeStatusListener(fn) {
    const idx = this.statusListeners.indexOf(fn)
    if (idx !== -1) {
      this.statusListeners.splice(idx, 1)
    }
  }

  _emitStatus(state, message = '') {
    this.lastError = state === 'error' ? message : ''
    for (let i = 0; i < this.statusListeners.length; i++) {
      try {
        this.statusListeners[i]({
          state,
          message,
          connected: this.connected,
          connecting: this.connecting,
          scanning: this.scanning,
          mac: this.connectedMac,
          name: this.connectedName,
        })
      } catch (e) {}
    }
  }

  startScan(onDevicesUpdate, durationMs = 12000) {
    this.stopScan()
    this.scanning = true
    this._emitStatus('scanning', 'Scanning BLE PC...')

    const discovered = {}
    const targetUuidNorm = BLE_UUIDS.SERVICE.toLowerCase().replace(/-/g, '')

    const onScanResult = (scanResult) => {
      if (!scanResult || !scanResult.dev_addr) return

      const mac = abToMac(scanResult.dev_addr)
      if (!mac) return

      const rssi = typeof scanResult.rssi === 'number' ? scanResult.rssi : -100
      const rawName = (scanResult.dev_name || scanResult.name || '').trim()

      // Check if device advertises our WatchControl Service UUID
      let hasService = false
      if (Array.isArray(scanResult.service_uuid_array)) {
        for (let i = 0; i < scanResult.service_uuid_array.length; i++) {
          const u = String(scanResult.service_uuid_array[i] || '')
            .toLowerCase()
            .replace(/-/g, '')
          if (u === targetUuidNorm || u.indexOf('7a657070') !== -1) {
            hasService = true
            break
          }
        }
      }

      // Keep named devices, matching WatchControl servers, or strong nearby peripherals
      if (!hasService && !rawName && rssi < -75) return

      const prev = discovered[mac]
      const displayName = rawName || (prev && prev.name) || (hasService ? 'WatchControl PC' : 'BLE Device')
      discovered[mac] = {
        mac,
        name: displayName,
        hasName: Boolean(rawName || (prev && prev.hasName)),
        hasService: Boolean(hasService || (prev && prev.hasService)),
        rssi,
      }

      const list = Object.keys(discovered)
        .map((m) => discovered[m])
        .sort((a, b) => {
          if (a.hasService !== b.hasService) return a.hasService ? -1 : 1
          if (a.hasName !== b.hasName) return a.hasName ? -1 : 1
          return b.rssi - a.rssi
        })
        .slice(0, 8)

      if (typeof onDevicesUpdate === 'function') {
        onDevicesUpdate(list)
      }
    }

    let ok = false
    try {
      ok = hmBle.mstStartScan(onScanResult)
    } catch (e) {
      console.log('mstStartScan error:', e)
      ok = false
    }

    if (!ok) {
      this.scanning = false
      this._emitStatus('error', 'Gagal memulai scan BLE')
      return false
    }

    this.scanTimer = setTimeout(() => {
      this.stopScan()
      this._emitStatus(this.connected ? 'connected' : 'idle', 'Scan selesai')
    }, durationMs)

    return true
  }

  stopScan() {
    if (this.scanTimer) {
      try {
        clearTimeout(this.scanTimer)
      } catch (e) {}
      this.scanTimer = null
    }
    if (this.scanning) {
      this.scanning = false
      try {
        hmBle.mstStopScan()
      } catch (e) {}
    }
  }

  connect(mac, name = 'Windows PC') {
    if (!mac) {
      this._emitStatus('error', 'Alamat MAC kosong')
      return
    }

    const addrAb = macToAb(mac)
    if (!addrAb) {
      this._emitStatus('error', 'Format MAC tidak valid')
      return
    }

    this.stopScan()
    if (this.connected || this.connectId !== null) {
      this.disconnect()
    }

    this.connecting = true
    this.connected = false
    this.connectedMac = mac.toUpperCase()
    this.connectedName = name || 'Windows PC'
    this._emitStatus('connecting', 'Menyambung ke ' + this.connectedName + '...')

    try {
      hmBle.mstConnect(addrAb, (result) => {
        if (!result || result.connected !== 0) {
          this.connecting = false
          this.connected = false
          this.connectId = null
          this.profilePid = null
          const reason = result && result.connected === 1 ? 'Koneksi BLE gagal' : 'Koneksi BLE terputus'
          this._emitStatus('disconnected', reason)
          return
        }

        this.connectId = result.connect_id
        this._prepareGattProfile(this.connectId, this.connectedMac, this.connectedName)
      })
    } catch (e) {
      this.connecting = false
      this._emitStatus('error', 'mstConnect error')
    }
  }

  _prepareGattProfile(connectId, mac, name) {
    const profileObj = buildGattProfileObject(connectId, mac, name)

    try {
      hmBle.mstOnPrepare((resp) => {
        this.connecting = false
        if (resp && resp.status === 0) {
          this.profilePid = resp.profile
          this.connected = true
          try {
            hmBle.mstOnCharaWriteComplete(() => {})
          } catch (e) {}
          this._emitStatus('connected', 'Terhubung ke ' + this.connectedName)
          this.sendPing()
        } else {
          const code = resp ? resp.status : -1
          this.connected = false
          this.profilePid = null
          this._emitStatus('error', 'GATT prepare gagal (' + code + ')')
          this.disconnect()
        }
      })

      setTimeout(() => {
        try {
          hmBle.mstBuildProfile(profileObj)
        } catch (e) {
          this.connecting = false
          this._emitStatus('error', 'mstBuildProfile gagal')
        }
      }, 60)
    } catch (e) {
      this.connecting = false
      this._emitStatus('error', 'GATT listener gagal')
    }
  }

  disconnect() {
    this.stopScan()
    try {
      hmBle.mstOffAllCb()
    } catch (e) {}
    if (this.profilePid !== null && this.profilePid !== undefined) {
      try {
        hmBle.mstDestroyProfileInstance(this.profilePid)
      } catch (e) {}
      this.profilePid = null
    }
    if (this.connectId !== null && this.connectId !== undefined) {
      try {
        hmBle.mstDisconnect(this.connectId)
      } catch (e) {}
      this.connectId = null
    }
    this.connected = false
    this.connecting = false
    this._emitStatus('disconnected', 'Terputus')
  }

  cleanup() {
    this.disconnect()
    this.statusListeners = []
  }

  _write(uint8Array, writeWithoutResponse) {
    if (!this.connected || this.profilePid === null || this.profilePid === undefined) {
      return false
    }
    try {
      const ab = uint8Array.buffer
      const len = uint8Array.byteLength
      if (
        writeWithoutResponse &&
        typeof hmBle.mstWriteCharacteristicWithoutResponse === 'function'
      ) {
        hmBle.mstWriteCharacteristicWithoutResponse(
          this.profilePid,
          BLE_UUIDS.CMD_CHAR,
          ab,
          len
        )
      } else {
        hmBle.mstWriteCharacteristic(
          this.profilePid,
          BLE_UUIDS.CMD_CHAR,
          ab,
          len
        )
      }
      return true
    } catch (e) {
      console.log('BLE write error:', e)
      return false
    }
  }

  canSendStreamNow() {
    const now = Date.now()
    if (now - this.lastFastSendMs >= STREAM_INTERVAL_MS) {
      this.lastFastSendMs = now
      return true
    }
    return false
  }

  canSendImuNow() {
    const now = Date.now()
    if (now - this.lastFastSendMs >= IMU_INTERVAL_MS) {
      this.lastFastSendMs = now
      return true
    }
    return false
  }

  sendMouseMove(dx, dy) {
    if (dx === 0 && dy === 0) return false
    return this._write(encodeMouseMove(this._nextSeq(), dx, dy), true)
  }

  sendMouseButton(button, action) {
    return this._write(encodeMouseButton(this._nextSeq(), button, action), false)
  }

  sendMouseScroll(vertical, horizontal = 0) {
    if (vertical === 0 && horizontal === 0) return false
    return this._write(encodeMouseScroll(this._nextSeq(), vertical, horizontal), true)
  }

  sendPresentCmd(cmd) {
    return this._write(encodePresentCmd(this._nextSeq(), cmd), false)
  }

  sendMediaCmd(cmd) {
    return this._write(encodeMediaCmd(this._nextSeq(), cmd), false)
  }

  sendGyroDelta(yawDps, pitchDps, recenter = false) {
    return this._write(
      encodeGyroDelta(this._nextSeq(), yawDps, pitchDps, recenter),
      !recenter
    )
  }

  sendImu6Dof(ax, ay, az, gxDps, gyDps, gzDps, dtMs, recenter = false, compassHeadingDeg = null) {
    return this._write(
      encodeImu6Dof(this._nextSeq(), ax, ay, az, gxDps, gyDps, gzDps, dtMs, recenter, compassHeadingDeg),
      !recenter
    )
  }

  sendPing() {
    return this._write(encodePing(this._nextSeq()), false)
  }
}
