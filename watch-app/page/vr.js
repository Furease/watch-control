import {
  createWidget,
  widget,
  prop,
  align,
  setStatusBarVisible,
} from '@zos/ui'
import { Accelerometer, Gyroscope, Compass, FREQ_MODE_LOW, FREQ_MODE_NORMAL, FREQ_MODE_HIGH } from '@zos/sensor'
import { back } from '@zos/router'
import {
  onKey,
  offKey,
  onGesture,
  offGesture,
  KEY_EVENT_CLICK,
  KEY_EVENT_LONG_PRESS,
} from '@zos/interaction'
import { COLORS, SCREEN_CENTER } from '../utils/constants'
import { drawWatchCanvas, createIconButton, createPillButton } from '../utils/ui-kit'
import {
  tapTick,
  confirmTick,
  keepScreenAwake,
  releaseScreenAwake,
  isTopPhysicalKey,
  isBottomPhysicalKey,
} from '../utils/haptic'

const CALIBRATION_SAMPLES = 20
const DIAL_CX = SCREEN_CENTER
const DIAL_CY = 224

Page({
  state: {
    active: false,
    calibrating: true,
    calCount: 0,
    calSumX: 0,
    calSumY: 0,
    calSumZ: 0,
    bias: { x: 0, y: 0, z: 0 },
    lastAccel: { x: 0, y: 0, z: 981 },
    lastHeadingDeg: null,
    lastCompassPollMs: 0,
    lastSendTimeMs: 0,
    pendingYawReset: false,
    sentInWindow: 0,
    lastHudMs: 0,
  },

  onInit() {
    this.app = getApp()
    this.ble = this.app.globalData.ble
    this.gyro = null
    this.accel = null
    this.compass = null
    this._onGyroChange = null
    keepScreenAwake(300)

    onGesture({
      callback: () => true,
    })

    // Physical buttons: Top = Pause/Resume (Long-press = Back), Bottom = Reset VR Yaw (eyes-free!)
    onKey({
      callback: (key, keyEvent) => {
        if (isTopPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.toggleActive()
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            back()
            return true
          }
        }
        if (isBottomPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.triggerYawReset()
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            this.startCalibration()
            return true
          }
        }
        return true
      },
    })
  },

  build() {
    setStatusBarVisible(false)
    drawWatchCanvas(COLORS.HAIRLINE, 2)

    // Dynamic Signal Orange bezel sweep ring (calibration progress -> live tracking ring)
    this.activeArc = createWidget(widget.ARC, {
      x: 4,
      y: 4,
      w: 458,
      h: 458,
      radius: 229,
      start_angle: -90,
      end_angle: -85,
      line_width: 3,
      color: COLORS.ACCENT,
    })
    this.activeArc.setEnable(false)

    // Top compact utility bar: Back + VR 6-DoF badge
    createIconButton({
      x: 128,
      y: 32,
      w: 44,
      h: 44,
      icon: 'icons/back.png',
      iconSize: 24,
      onClick: () => back(),
    })

    const modeBadge = createWidget(widget.TEXT, {
      x: 184,
      y: 34,
      w: 156,
      h: 40,
      text: 'VR 9-DOF IMU',
      text_size: 16,
      color: COLORS.INK_SOFT,
      align_h: align.LEFT,
      align_v: align.CENTER_V,
    })
    modeBadge.setEnable(false)

    // Center sculptural 6-DoF Tracker Dial (216x216 circle, tap to Pause/Resume)
    createWidget(widget.BUTTON, {
      x: DIAL_CX - 108,
      y: DIAL_CY - 108,
      w: 216,
      h: 216,
      radius: 108,
      normal_color: COLORS.SURFACE,
      press_color: COLORS.SURFACE_PRESS,
      text: '',
      click_func: () => this.toggleActive(),
    })

    this.dialRing = createWidget(widget.STROKE_RECT, {
      x: DIAL_CX - 108,
      y: DIAL_CY - 108,
      w: 216,
      h: 216,
      radius: 108,
      line_width: 2,
      color: COLORS.HAIRLINE,
    })
    this.dialRing.setEnable(false)

    const vrIcon = createWidget(widget.IMG, {
      x: DIAL_CX - 22,
      y: DIAL_CY - 64,
      src: 'icons/vr.png',
    })
    vrIcon.setEnable(false)

    this.stateLabel = createWidget(widget.TEXT, {
      x: DIAL_CX - 84,
      y: DIAL_CY - 6,
      w: 168,
      h: 28,
      text: 'ZEROING',
      text_size: 20,
      color: COLORS.ACCENT,
      align_h: align.CENTER_H,
      align_v: align.CENTER_V,
    })
    this.stateLabel.setEnable(false)

    this.metricsLabel = createWidget(widget.TEXT, {
      x: DIAL_CX - 84,
      y: DIAL_CY + 28,
      w: 168,
      h: 24,
      text: '0 Hz · 1.0G',
      text_size: 15,
      color: COLORS.INK_DIM,
      align_h: align.CENTER_H,
      align_v: align.CENTER_V,
    })
    this.metricsLabel.setEnable(false)

    // Bottom arc: Reset Yaw / Recenter button
    createPillButton({
      x: 130,
      y: 368,
      w: 206,
      h: 50,
      text: 'Reset Yaw',
      textSize: 17,
      textColor: COLORS.INK,
      icon: 'icons/recenter.png',
      iconSize: 28,
      normalColor: COLORS.SURFACE_ELEV,
      onClick: () => this.triggerYawReset(),
    })

    this.initSensors()
  },

  initSensors() {
    // No onChange callbacks on Accel or Compass — polled lazily on BLE transmit ticks to prevent QuickJS queue lag!
    try {
      this.accel = new Accelerometer()
      this.accel.setFreqMode(FREQ_MODE_NORMAL)
      this.accel.start()
    } catch (e) {
      console.log('Accelerometer init error:', e)
      this.accel = null
    }

    try {
      this.compass = new Compass()
      try {
        if (typeof this.compass.setFreqMode === 'function') {
          this.compass.setFreqMode(FREQ_MODE_LOW)
        }
      } catch (e) {}
      this.compass.start()
    } catch (e) {
      console.log('Compass init error:', e)
      this.compass = null
    }

    try {
      this.gyro = new Gyroscope()
      this.gyro.setFreqMode(FREQ_MODE_HIGH)
      this._onGyroChange = () => this.handleGyroTick()
      this.gyro.onChange(this._onGyroChange)
      this.gyro.start()
      this.startCalibration()
    } catch (e) {
      console.log('Gyroscope init error:', e)
      this.setDialState('NO SENSOR', false)
    }
  },

  startCalibration() {
    this.state.calibrating = true
    this.state.active = false
    this.state.calCount = 0
    this.state.calSumX = 0
    this.state.calSumY = 0
    this.state.calSumZ = 0
    this.state.lastSendTimeMs = 0
    this.state.pendingYawReset = true
    try {
      this.activeArc.setProperty(prop.MORE, {
        start_angle: -90,
        end_angle: -85,
        color: COLORS.ACCENT,
      })
      this.dialRing.setProperty(prop.MORE, { color: COLORS.HAIRLINE })
      this.stateLabel.setProperty(prop.MORE, { text: 'ZEROING', color: COLORS.ACCENT })
    } catch (e) {}
  },

  pollCompass() {
    if (!this.compass) return
    try {
      const calibrated = Boolean(this.compass.getStatus())
      const ang = this.compass.getDirectionAngle()
      if (calibrated && typeof ang === 'number' && !isNaN(ang) && ang >= 0 && ang <= 360) {
        this.state.lastHeadingDeg = ang
      } else {
        this.state.lastHeadingDeg = null
      }
    } catch (e) {
      this.state.lastHeadingDeg = null
    }
  },

  triggerYawReset() {
    tapTick()
    this.state.pendingYawReset = true
    const a = this.state.lastAccel
    this.ble.sendImu6Dof(a.x, a.y, a.z, 0, 0, 0, 25, true, this.state.lastHeadingDeg)
    try {
      this.stateLabel.setProperty(prop.MORE, { text: 'CENTERED', color: COLORS.ACCENT })
    } catch (e) {}
    setTimeout(() => {
      if (!this.state.calibrating) {
        try {
          this.stateLabel.setProperty(prop.MORE, {
            text: this.state.active ? 'TRACKING' : 'PAUSED',
            color: this.state.active ? COLORS.INK : COLORS.INK_DIM,
          })
        } catch (e) {}
      }
    }, 320)
  },

  toggleActive() {
    if (this.state.calibrating) return
    tapTick()
    this.state.active = !this.state.active
    this.state.lastSendTimeMs = Date.now()
    this.setDialState(this.state.active ? 'TRACKING' : 'PAUSED', this.state.active)
  },

  setDialState(label, isLive) {
    try {
      this.stateLabel.setProperty(prop.MORE, {
        text: label,
        color: isLive ? COLORS.INK : COLORS.INK_DIM,
      })
      this.dialRing.setProperty(prop.MORE, {
        color: isLive ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      this.activeArc.setProperty(prop.MORE, {
        start_angle: 0,
        end_angle: 360,
        color: isLive ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      if (!isLive) {
        this.metricsLabel.setProperty(prop.MORE, { text: '0 Hz · Standby' })
      }
    } catch (e) {}
  },

  handleGyroTick() {
    if (!this.gyro) return

    if (this.state.calibrating) {
      const gCal = this.gyro.getCurrent()
      if (!gCal) return
      this.state.calSumX += gCal.x || 0
      this.state.calSumY += gCal.y || 0
      this.state.calSumZ += gCal.z || 0
      this.state.calCount += 1

      const sweep = Math.round((this.state.calCount / CALIBRATION_SAMPLES) * 360)
      try {
        this.activeArc.setProperty(prop.MORE, {
          start_angle: -90,
          end_angle: -90 + Math.max(5, sweep),
        })
      } catch (e) {}

      if (this.state.calCount >= CALIBRATION_SAMPLES) {
        this.state.bias = {
          x: this.state.calSumX / this.state.calCount,
          y: this.state.calSumY / this.state.calCount,
          z: this.state.calSumZ / this.state.calCount,
        }
        this.state.calibrating = false
        this.state.active = true
        this.state.lastSendTimeMs = Date.now()
        this.state.lastHudMs = Date.now()
        this.state.lastCompassPollMs = 0
        this.state.sentInWindow = 0
        confirmTick()
        this.setDialState('TRACKING', true)
      }
      return
    }

    if (!this.state.active) return
    // Early-exit BEFORE native sensor IPC calls so QuickJS never falls behind
    if (!this.ble.canSendImuNow()) return

    const g = this.gyro.getCurrent()
    if (!g) return

    if (this.accel) {
      try {
        const aNow = this.accel.getCurrent()
        if (aNow) {
          this.state.lastAccel = {
            x: aNow.x || 0,
            y: aNow.y || 0,
            z: aNow.z || 0,
          }
        }
      } catch (e) {}
    }

    const now = Date.now()
    const dtMs = this.state.lastSendTimeMs > 0 ? Math.max(5, Math.min(250, now - this.state.lastSendTimeMs)) : 32
    this.state.lastSendTimeMs = now

    const a = this.state.lastAccel
    const gx = (g.x || 0) - this.state.bias.x
    const gy = (g.y || 0) - this.state.bias.y
    const gz = (g.z || 0) - this.state.bias.z

    const recenter = this.state.pendingYawReset
    this.state.pendingYawReset = false

    // Poll compass only every 300ms (~3 Hz) and send lightweight 16-byte packets in between
    let headingToSend = null
    if (now - this.state.lastCompassPollMs >= 300) {
      this.state.lastCompassPollMs = now
      this.pollCompass()
      headingToSend = this.state.lastHeadingDeg
    }

    this.ble.sendImu6Dof(a.x, a.y, a.z, gx, gy, gz, dtMs, recenter, headingToSend)
    this.state.sentInWindow += 1

    // Refresh watch HUD softly every 700ms so UI updates never stall BLE cadence
    if (now - this.state.lastHudMs >= 700) {
      const hz = Math.round((this.state.sentInWindow * 1000) / (now - this.state.lastHudMs))
      this.state.sentInWindow = 0
      this.state.lastHudMs = now
      const magStr =
        this.state.lastHeadingDeg !== null
          ? 'MAG ' + Math.round(this.state.lastHeadingDeg) + '°'
          : 'CAL 8'
      try {
        this.metricsLabel.setProperty(prop.MORE, {
          text: hz + ' Hz · ' + magStr,
        })
      } catch (e) {}
    }
  },

  onDestroy() {
    if (this.compass) {
      try {
        this.compass.stop()
      } catch (e) {}
      this.compass = null
    }
    if (this.gyro) {
      try {
        if (this._onGyroChange) this.gyro.offChange(this._onGyroChange)
        this.gyro.stop()
      } catch (e) {}
      this.gyro = null
    }
    if (this.accel) {
      try {
        this.accel.stop()
      } catch (e) {}
      this.accel = null
    }
    offGesture()
    offKey()
    releaseScreenAwake()
  },
})
