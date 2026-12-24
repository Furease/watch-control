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
  KEY_EVENT_LONG_PRESS,
} from '@zos/interaction'
import { COLORS, PRESENT_CMD } from '../utils/constants'
import { mapGyroToAirMouse, WristFlickDetector } from '../utils/protocol'
import { drawWatchCanvas, createIconButton, createPillButton } from '../utils/ui-kit'
import {
  tapTick,
  keepScreenAwake,
  releaseScreenAwake,
  isTopPhysicalKey,
  isBottomPhysicalKey,
} from '../utils/haptic'

const CALIBRATION_SAMPLES = 12

Page({
  state: {
    pointerActive: false,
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
    this.flashTimer = null
    this.flickDetector = new WristFlickDetector({
      triggerDps: 175,
      freezeDps: 80,
      neutralDps: 45,
      lockoutMs: 650,
      postClickFreezeMs: 200,
    })
    keepScreenAwake(300)

    onGesture({
      callback: () => true,
    })

    onKey({
      callback: (key, keyEvent) => {
        if (isTopPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendPresentCmd(PRESENT_CMD.NEXT_SLIDE)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            back()
            return true
          }
        }
        if (isBottomPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendPresentCmd(PRESENT_CMD.PREV_SLIDE)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            this.togglePointer()
            return true
          }
        }
        return true
      },
    })
  },

  build() {
    setStatusBarVisible(false)
    this.bezel = drawWatchCanvas(COLORS.HAIRLINE, 2)

    // Top compact utility arc: Back | F5 | ESC
    createIconButton({
      x: 124,
      y: 32,
      w: 44,
      h: 44,
      icon: 'icons/back.png',
      iconSize: 24,
      onClick: () => back(),
    })

    createPillButton({
      x: 180,
      y: 32,
      w: 74,
      h: 44,
      text: 'F5',
      textSize: 16,
      textColor: COLORS.INK,
      onClick: () => {
        this.ble.sendPresentCmd(PRESENT_CMD.START_SLIDESHOW)
      },
    })

    createPillButton({
      x: 264,
      y: 32,
      w: 74,
      h: 44,
      text: 'ESC',
      textSize: 16,
      textColor: COLORS.INK_SOFT,
      onClick: () => {
        this.ble.sendPresentCmd(PRESENT_CMD.EXIT_SLIDESHOW)
      },
    })

    // Asymmetric hardware clicker layout: compact PREV on left, dominant NEXT on right
    createIconButton({
      x: 48,
      y: 122,
      w: 112,
      h: 212,
      radius: 44,
      icon: 'icons/chev_left.png',
      iconSize: 36,
      normalColor: COLORS.SURFACE,
      pressColor: COLORS.SURFACE_PRESS,
      borderColor: COLORS.HAIRLINE,
      onClick: () => {
        tapTick()
        this.ble.sendPresentCmd(PRESENT_CMD.PREV_SLIDE)
      },
    })

    // Dominant Next surface with crisp Signal Orange hairline framing
    createIconButton({
      x: 172,
      y: 110,
      w: 246,
      h: 236,
      radius: 54,
      icon: 'icons/chev_right.png',
      iconSize: 46,
      normalColor: COLORS.SURFACE_ELEV,
      pressColor: COLORS.SURFACE_PRESS,
      borderColor: COLORS.ACCENT,
      borderWidth: 2,
      onClick: () => {
        tapTick()
        this.ble.sendPresentCmd(PRESENT_CMD.NEXT_SLIDE)
      },
    })

    this.nextSub = createWidget(widget.TEXT, {
      x: 172,
      y: 286,
      w: 246,
      h: 24,
      text: 'NEXT · FLICK',
      text_size: 14,
      color: COLORS.INK_DIM,
      align_h: align.CENTER_H,
      align_v: align.CENTER_V,
    })
    this.nextSub.setEnable(false)

    // Bottom arc: Blank screen & Gyro Laser Pointer
    createPillButton({
      x: 106,
      y: 370,
      w: 120,
      h: 48,
      text: 'Blank',
      textSize: 16,
      textColor: COLORS.INK_SOFT,
      icon: 'icons/blank.png',
      iconSize: 24,
      onClick: () => {
        this.ble.sendPresentCmd(PRESENT_CMD.BLACK_SCREEN)
      },
    })

    this.pointerControl = createPillButton({
      x: 240,
      y: 370,
      w: 120,
      h: 48,
      text: 'Laser',
      textSize: 16,
      textColor: COLORS.INK,
      icon: 'icons/pointer.png',
      iconSize: 24,
      onClick: () => this.togglePointer(),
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
    } catch (e) {
      console.log('Presentation Gyroscope init error:', e)
      this.gyro = null
    }
  },

  flashCaption(text) {
    if (this.flashTimer) {
      clearTimeout(this.flashTimer)
      this.flashTimer = null
    }
    try {
      this.nextSub.setProperty(prop.MORE, { text, color: COLORS.ACCENT })
    } catch (e) {}
    this.flashTimer = setTimeout(() => {
      this.flashTimer = null
      try {
        this.nextSub.setProperty(prop.MORE, {
          text: 'NEXT · FLICK',
          color: COLORS.INK_DIM,
        })
      } catch (e) {}
    }, 380)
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
      if (this.state.calCount >= CALIBRATION_SAMPLES) {
        this.state.bias = {
          x: this.state.calSumX / this.state.calCount,
          y: this.state.calSumY / this.state.calCount,
          z: this.state.calSumZ / this.state.calCount,
        }
        this.state.calibrating = false
        this.flickDetector.reset()
      }
      return
    }

    // Wrist-flick slide navigation: Right flick = Next Slide, Left flick = Previous Slide
    const flick = this.flickDetector.update(
      cur,
      this.state.bias,
      Date.now(),
      this.app.globalData.rightWrist
    )

    if (flick.click === 'right') {
      tapTick()
      this.ble.sendPresentCmd(PRESENT_CMD.NEXT_SLIDE)
      this.flashCaption('NEXT >')
      return
    }
    if (flick.click === 'left') {
      tapTick()
      this.ble.sendPresentCmd(PRESENT_CMD.PREV_SLIDE)
      this.flashCaption('< PREV')
      return
    }

    // Optional Laser pointer movement (pauses cleanly while wrist is twisting for a flick)
    if (!this.state.pointerActive || flick.freezeCursor) return
    if (!this.ble.canSendStreamNow()) return

    const sens = this.app.globalData.getSensitivity().value
    const mapped = mapGyroToAirMouse(
      cur,
      this.state.bias,
      sens,
      this.app.globalData.rightWrist
    )
    this.ble.sendGyroDelta(mapped.yawDps, mapped.pitchDps, false)
  },

  togglePointer() {
    tapTick()
    if (this.state.pointerActive) {
      this.stopPointer()
    } else {
      this.startPointer()
    }
  },

  startPointer() {
    if (!this.gyro) {
      this.initGyro()
    }
    if (!this.gyro) return

    this.state.pointerActive = true
    try {
      this.bezel.setProperty(prop.MORE, { color: COLORS.ACCENT })
      this.pointerControl.btn.setProperty(prop.MORE, {
        normal_color: COLORS.ACCENT,
        press_color: COLORS.ACCENT_PRESS,
      })
      this.pointerControl.border.setProperty(prop.MORE, { color: COLORS.ACCENT })
    } catch (e) {}
  },

  stopPointer() {
    this.state.pointerActive = false
    this.ble.sendGyroDelta(0, 0, true)
    try {
      this.bezel.setProperty(prop.MORE, { color: COLORS.HAIRLINE })
      this.pointerControl.btn.setProperty(prop.MORE, {
        normal_color: COLORS.SURFACE,
        press_color: COLORS.SURFACE_PRESS,
      })
      this.pointerControl.border.setProperty(prop.MORE, { color: COLORS.HAIRLINE })
    } catch (e) {}
  },

  onDestroy() {
    if (this.flashTimer) {
      clearTimeout(this.flashTimer)
      this.flashTimer = null
    }
    if (this.state.pointerActive) {
      this.ble.sendGyroDelta(0, 0, true)
      this.state.pointerActive = false
    }
    if (this.gyro) {
      try {
        if (this._onGyroChange) this.gyro.offChange(this._onGyroChange)
        this.gyro.stop()
      } catch (e) {}
      this.gyro = null
    }
    offGesture()
    offKey()
    releaseScreenAwake()
  },
})
