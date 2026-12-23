import {
  createWidget,
  widget,
  prop,
  align,
  setStatusBarVisible,
} from '@zos/ui'
import { Gyroscope, FREQ_MODE_HIGH } from '@zos/sensor'
import { back } from '@zos/router'
import {
  onKey,
  offKey,
  onGesture,
  offGesture,
  KEY_EVENT_CLICK,
  KEY_EVENT_DOUBLE_CLICK,
  KEY_EVENT_LONG_PRESS,
} from '@zos/interaction'
import {
  COLORS,
  SCREEN_CENTER,
  MOUSE_BTN,
  MOUSE_ACT,
} from '../utils/constants'
import { mapGyroToAirMouse, WristFlickDetector } from '../utils/protocol'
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
const DOT_MAX_OFFSET = 46

Page({
  state: {
    active: false,
    calibrating: true,
    calCount: 0,
    calSumX: 0,
    calSumY: 0,
    calSumZ: 0,
    bias: { x: 0, y: 0, z: 0 },
  },

  onInit() {
    this.app = getApp()
    this.ble = this.app.globalData.ble
    this.gyro = null
    this._onGyroChange = null
    this.flickDetector = new WristFlickDetector()
    this.clickFlashTimer = null
    keepScreenAwake(300)

    onGesture({
      callback: () => true,
    })

    onKey({
      callback: (key, keyEvent) => {
        if (isTopPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.CLICK)
            return true
          }
          if (keyEvent === KEY_EVENT_DOUBLE_CLICK) {
            this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.DOUBLE_CLICK)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            back()
            return true
          }
        }
        if (isBottomPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendMouseButton(MOUSE_BTN.RIGHT, MOUSE_ACT.CLICK)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            this.toggleActive()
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

    // Dynamic Signal Orange bezel sweep arc (shows calibration sweep -> live armed ring)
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

    // Top compact utility arc: Back | Sensitivity | Wrist side
    createIconButton({
      x: 124,
      y: 32,
      w: 44,
      h: 44,
      icon: 'icons/back.png',
      iconSize: 24,
      onClick: () => back(),
    })

    const sens = this.app.globalData.getSensitivity()
    this.sensControl = createPillButton({
      x: 178,
      y: 32,
      w: 72,
      h: 44,
      text: sens.label,
      textSize: 16,
      textColor: COLORS.INK,
      onClick: () => {
        const next = this.app.globalData.cycleSensitivity()
        try {
          this.sensControl.btn.setProperty(prop.MORE, { text: next.label })
        } catch (e) {}
      },
    })

    this.wristControl = createPillButton({
      x: 260,
      y: 32,
      w: 80,
      h: 44,
      text: this.app.globalData.rightWrist ? 'Right' : 'Left',
      textSize: 16,
      textColor: COLORS.INK_SOFT,
      onClick: () => {
        const right = this.app.globalData.toggleWrist()
        try {
          this.wristControl.btn.setProperty(prop.MORE, {
            text: right ? 'Right' : 'Left',
          })
        } catch (e) {}
      },
    })

    // Center sculptural Gimbal / Attitude Clutch Dial (216x216 circle)
    this.clutchBtn = createWidget(widget.BUTTON, {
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

    // Inner precision reticle circle + cardinal hairlines
    const innerRing = createWidget(widget.ARC, {
      x: DIAL_CX - 64,
      y: DIAL_CY - 64,
      w: 128,
      h: 128,
      radius: 64,
      start_angle: 0,
      end_angle: 360,
      line_width: 1,
      color: COLORS.HAIRLINE_SUB,
    })
    innerRing.setEnable(false)

    const ticks = [
      { x: DIAL_CX - 1, y: DIAL_CY - 96, w: 2, h: 12 },
      { x: DIAL_CX - 1, y: DIAL_CY + 84, w: 2, h: 12 },
      { x: DIAL_CX - 96, y: DIAL_CY - 1, w: 12, h: 2 },
      { x: DIAL_CX + 84, y: DIAL_CY - 1, w: 12, h: 2 },
    ]
    for (let i = 0; i < ticks.length; i++) {
      const t = createWidget(widget.FILL_RECT, {
        x: ticks[i].x,
        y: ticks[i].y,
        w: ticks[i].w,
        h: ticks[i].h,
        color: COLORS.HAIRLINE,
      })
      t.setEnable(false)
    }

    // Live moving gimbal reticle dot
    this.liveDot = createWidget(widget.CIRCLE, {
      center_x: DIAL_CX,
      center_y: DIAL_CY,
      radius: 7,
      color: COLORS.ACCENT,
    })
    this.liveDot.setEnable(false)

    // Clean tracked state readout below dial center
    this.stateLabel = createWidget(widget.TEXT, {
      x: DIAL_CX - 70,
      y: DIAL_CY + 44,
      w: 140,
      h: 24,
      text: 'ZEROING',
      text_size: 16,
      color: COLORS.INK_SOFT,
      align_h: align.CENTER_H,
      align_v: align.CENTER_V,
    })
    this.stateLabel.setEnable(false)

    // Bottom tactile controls: L | Recenter reticle | R
    createPillButton({
      x: 100,
      y: 368,
      w: 80,
      h: 50,
      text: 'L',
      textSize: 18,
      textColor: COLORS.INK_SOFT,
      onClick: () => {
        this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.CLICK)
      },
    })

    createIconButton({
      x: 194,
      y: 368,
      w: 78,
      h: 50,
      radius: 25,
      icon: 'icons/recenter.png',
      iconSize: 28,
      normalColor: COLORS.SURFACE_ELEV,
      onClick: () => {
        tapTick()
        this.startCalibration()
      },
    })

    createPillButton({
      x: 286,
      y: 368,
      w: 80,
      h: 50,
      text: 'R',
      textSize: 18,
      textColor: COLORS.INK_SOFT,
      onClick: () => {
        this.ble.sendMouseButton(MOUSE_BTN.RIGHT, MOUSE_ACT.CLICK)
      },
    })

    this.initGyro()
  },

  initGyro() {
    try {
      this.gyro = new Gyroscope()
      this.gyro.setFreqMode(FREQ_MODE_HIGH)
      this._onGyroChange = () => this.handleGyroSample()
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
    this.flickDetector.reset()
    this.ble.sendGyroDelta(0, 0, true)
    this.resetDot()
    try {
      this.activeArc.setProperty(prop.MORE, {
        start_angle: -90,
        end_angle: -85,
        color: COLORS.ACCENT,
      })
      this.dialRing.setProperty(prop.MORE, { color: COLORS.HAIRLINE })
      this.stateLabel.setProperty(prop.MORE, { text: 'ZEROING', color: COLORS.ACCENT })
      this.liveDot.setProperty(prop.MORE, { color: COLORS.ACCENT })
    } catch (e) {}
  },

  toggleActive() {
    if (this.state.calibrating) return
    tapTick()
    this.state.active = !this.state.active
    this.flickDetector.reset()
    if (!this.state.active) {
      this.ble.sendGyroDelta(0, 0, true)
      this.resetDot()
      this.setDialState('PAUSED', false)
    } else {
      this.setDialState('LIVE', true)
    }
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
      this.liveDot.setProperty(prop.MORE, {
        color: isLive ? COLORS.ACCENT : COLORS.INK_DIM,
      })
      this.activeArc.setProperty(prop.MORE, {
        start_angle: 0,
        end_angle: 360,
        color: isLive ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
    } catch (e) {}
  },

  resetDot() {
    try {
      this.liveDot.setProperty(prop.MORE, {
        center_x: DIAL_CX,
        center_y: DIAL_CY,
      })
    } catch (e) {}
  },

  flashClickLabel(text) {
    if (this.clickFlashTimer) {
      clearTimeout(this.clickFlashTimer)
      this.clickFlashTimer = null
    }
    try {
      this.stateLabel.setProperty(prop.MORE, { text, color: COLORS.ACCENT })
    } catch (e) {}
    this.clickFlashTimer = setTimeout(() => {
      this.clickFlashTimer = null
      if (!this.state.calibrating) {
        try {
          this.stateLabel.setProperty(prop.MORE, {
            text: this.state.active ? 'LIVE' : 'PAUSED',
            color: this.state.active ? COLORS.INK : COLORS.INK_DIM,
          })
        } catch (e) {}
      }
    }, 340)
  },

  handleGyroSample() {
    if (!this.gyro) return
    const cur = this.gyro.getCurrent()
    if (!cur) return

    if (this.state.calibrating) {
      this.state.calSumX += cur.x || 0
      this.state.calSumY += cur.y || 0
      this.state.calSumZ += cur.z || 0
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
        this.flickDetector.reset()
        confirmTick()
        this.setDialState('LIVE', true)
      }
      return
    }

    if (!this.state.active) return

    // Run wrist-flick click detection on EVERY raw gyro tick so fast flick peaks are never missed
    const flick = this.flickDetector.update(
      cur,
      this.state.bias,
      Date.now(),
      this.app.globalData.rightWrist
    )

    if (flick.click === 'left') {
      tapTick()
      this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.CLICK)
      this.flashClickLabel('L-CLICK')
      return
    }
    if (flick.click === 'right') {
      tapTick()
      this.ble.sendMouseButton(MOUSE_BTN.RIGHT, MOUSE_ACT.CLICK)
      this.flashClickLabel('R-CLICK')
      return
    }

    // Freeze cursor movement while wrist is twisting into/out of a flick click
    if (flick.freezeCursor) return

    if (!this.ble.canSendStreamNow()) return

    const sens = this.app.globalData.getSensitivity().value
    const mapped = mapGyroToAirMouse(
      cur,
      this.state.bias,
      sens,
      this.app.globalData.rightWrist
    )

    // Move reticle dot subtly to give physical attitude feedback
    const ox = Math.max(-DOT_MAX_OFFSET, Math.min(DOT_MAX_OFFSET, Math.round(mapped.yawDps * 0.6)))
    const oy = Math.max(-DOT_MAX_OFFSET, Math.min(DOT_MAX_OFFSET, Math.round(mapped.pitchDps * 0.6)))
    try {
      this.liveDot.setProperty(prop.MORE, {
        center_x: DIAL_CX + ox,
        center_y: DIAL_CY + oy,
      })
    } catch (e) {}

    this.ble.sendGyroDelta(mapped.yawDps, mapped.pitchDps, false)
  },

  onDestroy() {
    if (this.clickFlashTimer) {
      clearTimeout(this.clickFlashTimer)
      this.clickFlashTimer = null
    }
    if (this.gyro) {
      try {
        if (this._onGyroChange) this.gyro.offChange(this._onGyroChange)
        this.gyro.stop()
      } catch (e) {}
      this.gyro = null
    }
    this.ble.sendGyroDelta(0, 0, true)
    offGesture()
    offKey()
    releaseScreenAwake()
  },
})
