import { localStorage } from '@zos/storage'
import { BlePcManager } from './utils/ble-manager'
import { SENSITIVITY_PRESETS } from './utils/constants'

const STORAGE_KEYS = {
  MAC: 'wc_pc_mac',
  NAME: 'wc_pc_name',
  SENS_IDX: 'wc_sens_idx',
  WRIST_RIGHT: 'wc_wrist_right',
}

App({
  globalData: {
    ble: null,
    savedMac: '',
    savedName: '',
    sensitivityIndex: 1, // default 1.5x
    rightWrist: false,

    getSensitivity() {
      const idx = this.sensitivityIndex % SENSITIVITY_PRESETS.length
      return SENSITIVITY_PRESETS[idx]
    },

    cycleSensitivity() {
      this.sensitivityIndex = (this.sensitivityIndex + 1) % SENSITIVITY_PRESETS.length
      try {
        localStorage.setItem(STORAGE_KEYS.SENS_IDX, String(this.sensitivityIndex))
      } catch (e) {}
      return this.getSensitivity()
    },

    toggleWrist() {
      this.rightWrist = !this.rightWrist
      try {
        localStorage.setItem(STORAGE_KEYS.WRIST_RIGHT, this.rightWrist ? '1' : '0')
      } catch (e) {}
      return this.rightWrist
    },

    savePcTarget(mac, name) {
      this.savedMac = mac || ''
      this.savedName = name || 'Windows PC'
      try {
        localStorage.setItem(STORAGE_KEYS.MAC, this.savedMac)
        localStorage.setItem(STORAGE_KEYS.NAME, this.savedName)
      } catch (e) {}
    },
  },

  onCreate() {
    this.globalData.ble = new BlePcManager()
    try {
      const mac = localStorage.getItem(STORAGE_KEYS.MAC)
      const name = localStorage.getItem(STORAGE_KEYS.NAME)
      const sensIdx = localStorage.getItem(STORAGE_KEYS.SENS_IDX)
      const wrist = localStorage.getItem(STORAGE_KEYS.WRIST_RIGHT)

      if (mac) this.globalData.savedMac = mac
      if (name) this.globalData.savedName = name
      if (sensIdx !== null && sensIdx !== undefined && sensIdx !== '') {
        const parsed = parseInt(sensIdx, 10)
        if (!isNaN(parsed) && parsed >= 0 && parsed < SENSITIVITY_PRESETS.length) {
          this.globalData.sensitivityIndex = parsed
        }
      }
      if (wrist === '1') this.globalData.rightWrist = true
    } catch (e) {
      console.log('localStorage load error:', e)
    }
  },

  onDestroy() {
    if (this.globalData.ble) {
      this.globalData.ble.cleanup()
    }
  },
})
