import {
  createWidget,
  widget,
  prop,
  align,
  event,
  setStatusBarVisible,
} from '@zos/ui'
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
import { computeTouchDelta } from '../utils/protocol'
import { drawWatchCanvas, createIconButton } from '../utils/ui-kit'
import {
  tapTick,
  keepScreenAwake,
  releaseScreenAwake,
  isTopPhysicalKey,
  isBottomPhysicalKey,
} from '../utils/haptic'

Page({
  state: {
    scrollMode: false,
    dragLocked: false,
    touching: false,
    downX: 0,
    downY: 0,
    downTime: 0,
    lastX: 0,
    lastY: 0,
    totalMove: 0,
    accumDx: 0,
    accumDy: 0,
    lastTapTime: 0,
  },

  onInit() {
    this.app = getApp()
    this.ble = this.app.globalData.ble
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
            this.exitPage()
            return true
          }
        }
        if (isBottomPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendMouseButton(MOUSE_BTN.RIGHT, MOUSE_ACT.CLICK)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            this.toggleDragLock()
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

    // Top compact circular icon bar (3 clean 44x44 buttons inside top bezel arc)
    createIconButton({
      x: 138,
      y: 30,
      w: 44,
      h: 44,
      icon: 'icons/back.png',
      iconSize: 24,
      onClick: () => this.exitPage(),
    })

    this.scrollControl = createIconButton({
      x: 211,
      y: 30,
      w: 44,
      h: 44,
      icon: 'icons/scroll.png',
      iconSize: 24,
      onClick: () => {
        this.state.scrollMode = !this.state.scrollMode
        this.refreshIndicators()
      },
    })

    this.dragControl = createIconButton({
      x: 284,
      y: 30,
      w: 44,
      h: 44,
      icon: 'icons/drag.png',
      iconSize: 24,
      onClick: () => this.toggleDragLock(),
    })

    // Main precision matte glass Trackpad surface (squircle contoured cleanly inside round bezel)
    const pad = createWidget(widget.FILL_RECT, {
      x: 48,
      y: 88,
      w: 370,
      h: 268,
      radius: 78,
      color: COLORS.SURFACE,
    })

    this.padBorder = createWidget(widget.STROKE_RECT, {
      x: 48,
      y: 88,
      w: 370,
      h: 268,
      radius: 78,
      line_width: 1,
      color: COLORS.HAIRLINE,
    })
    this.padBorder.setEnable(false)

    // Subtle precision 5x3 tactile micro-dot matrix on trackpad surface
    const cols = [113, 173, 233, 293, 353]
    const rows = [154, 222, 290]
    for (let r = 0; r < rows.length; r++) {
      for (let c = 0; c < cols.length; c++) {
        const isCenter = c === 2 && r === 1
        const dot = createWidget(widget.CIRCLE, {
          center_x: cols[c],
          center_y: rows[r],
          radius: isCenter ? 2 : 1,
          color: isCenter ? COLORS.INK_DIM : COLORS.HAIRLINE,
        })
        dot.setEnable(false)
      }
    }

    // Fine center reticle cross
    const hTick = createWidget(widget.FILL_RECT, {
      x: SCREEN_CENTER - 10,
      y: 221,
      w: 20,
      h: 2,
      color: COLORS.HAIRLINE,
    })
    hTick.setEnable(false)
    const vTick = createWidget(widget.FILL_RECT, {
      x: SCREEN_CENTER - 1,
      y: 212,
      w: 2,
      h: 20,
      color: COLORS.HAIRLINE,
    })
    vTick.setEnable(false)

    // Understated micro-tag inside lower edge of trackpad
    this.modeTag = createWidget(widget.TEXT, {
      x: 153,
      y: 324,
      w: 160,
      h: 22,
      text: 'PAD',
      text_size: 14,
      color: COLORS.INK_DIM,
      align_h: align.CENTER_H,
      align_v: align.CENTER_V,
    })
    this.modeTag.setEnable(false)

    pad.addEventListener(event.CLICK_DOWN, (info) => {
      this.state.touching = true
      this.state.downX = info.x
      this.state.downY = info.y
      this.state.lastX = info.x
      this.state.lastY = info.y
      this.state.downTime = Date.now()
      this.state.totalMove = 0
      this.state.accumDx = 0
      this.state.accumDy = 0
    })

    pad.addEventListener(event.MOVE, (info) => {
      if (!this.state.touching) return

      const sens = this.app.globalData.getSensitivity().value
      const res = computeTouchDelta(
        this.state.lastX,
        this.state.lastY,
        info.x,
        info.y,
        sens
      )
      this.state.lastX = info.x
      this.state.lastY = info.y
      this.state.totalMove += res.rawDist

      if (this.state.scrollMode) {
        this.state.accumDy += -(res.dy * 3)
        this.state.accumDx += res.dx * 2
        if (this.ble.canSendStreamNow()) {
          if (Math.abs(this.state.accumDy) >= 15 || Math.abs(this.state.accumDx) >= 15) {
            this.ble.sendMouseScroll(this.state.accumDy, this.state.accumDx)
            this.state.accumDx = 0
            this.state.accumDy = 0
          }
        }
      } else {
        this.state.accumDx += res.dx
        this.state.accumDy += res.dy
        if (this.ble.canSendStreamNow()) {
          if (this.state.accumDx !== 0 || this.state.accumDy !== 0) {
            this.ble.sendMouseMove(this.state.accumDx, this.state.accumDy)
            this.state.accumDx = 0
            this.state.accumDy = 0
          }
        }
      }
    })

    pad.addEventListener(event.CLICK_UP, () => {
      if (!this.state.touching) return
      this.state.touching = false

      const elapsed = Date.now() - this.state.downTime

      if (this.state.totalMove >= 10) {
        if (this.state.accumDx !== 0 || this.state.accumDy !== 0) {
          if (this.state.scrollMode) {
            this.ble.sendMouseScroll(this.state.accumDy, this.state.accumDx)
          } else {
            this.ble.sendMouseMove(this.state.accumDx, this.state.accumDy)
          }
          this.state.accumDx = 0
          this.state.accumDy = 0
        }
        return
      }

      if (elapsed < 260 && this.state.totalMove < 12) {
        const now = Date.now()
        tapTick()
        if (now - this.state.lastTapTime < 320) {
          this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.DOUBLE_CLICK)
          this.state.lastTapTime = 0
        } else {
          this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.CLICK)
          this.state.lastTapTime = now
        }
      }
    })

    // Bottom ergonomic split mouse rocker (L | R) contoured inside lower bezel arc
    createWidget(widget.BUTTON, {
      x: 102,
      y: 370,
      w: 128,
      h: 50,
      radius: 25,
      normal_color: COLORS.SURFACE,
      press_color: COLORS.SURFACE_PRESS,
      color: COLORS.INK_SOFT,
      text_size: 18,
      text: 'L',
      click_func: () => {
        this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.CLICK)
      },
    })
    const lRing = createWidget(widget.STROKE_RECT, {
      x: 102,
      y: 370,
      w: 128,
      h: 50,
      radius: 25,
      line_width: 1,
      color: COLORS.HAIRLINE,
    })
    lRing.setEnable(false)

    createWidget(widget.BUTTON, {
      x: 236,
      y: 370,
      w: 128,
      h: 50,
      radius: 25,
      normal_color: COLORS.SURFACE,
      press_color: COLORS.SURFACE_PRESS,
      color: COLORS.INK_SOFT,
      text_size: 18,
      text: 'R',
      click_func: () => {
        this.ble.sendMouseButton(MOUSE_BTN.RIGHT, MOUSE_ACT.CLICK)
      },
    })
    const rRing = createWidget(widget.STROKE_RECT, {
      x: 236,
      y: 370,
      w: 128,
      h: 50,
      radius: 25,
      line_width: 1,
      color: COLORS.HAIRLINE,
    })
    rRing.setEnable(false)
  },

  toggleDragLock() {
    tapTick()
    this.state.dragLocked = !this.state.dragLocked
    this.ble.sendMouseButton(
      MOUSE_BTN.LEFT,
      this.state.dragLocked ? MOUSE_ACT.DOWN : MOUSE_ACT.UP
    )
    this.refreshIndicators()
  },

  refreshIndicators() {
    const anyArmed = this.state.scrollMode || this.state.dragLocked
    try {
      this.bezel.setProperty(prop.MORE, {
        color: anyArmed ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      this.padBorder.setProperty(prop.MORE, {
        color: anyArmed ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      this.scrollControl.btn.setProperty(prop.MORE, {
        normal_color: this.state.scrollMode ? COLORS.ACCENT : COLORS.SURFACE,
        press_color: this.state.scrollMode ? COLORS.ACCENT_PRESS : COLORS.SURFACE_PRESS,
      })
      this.dragControl.btn.setProperty(prop.MORE, {
        normal_color: this.state.dragLocked ? COLORS.ACCENT : COLORS.SURFACE,
        press_color: this.state.dragLocked ? COLORS.ACCENT_PRESS : COLORS.SURFACE_PRESS,
      })
      this.modeTag.setProperty(prop.MORE, {
        text: this.state.scrollMode
          ? 'SCROLL'
          : this.state.dragLocked
            ? 'DRAG HOLD'
            : 'PAD',
        color: anyArmed ? COLORS.ACCENT : COLORS.INK_DIM,
      })
    } catch (e) {}
  },

  exitPage() {
    if (this.state.dragLocked) {
      this.state.dragLocked = false
      this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.UP)
    }
    back()
  },

  onDestroy() {
    if (this.state.dragLocked) {
      this.ble.sendMouseButton(MOUSE_BTN.LEFT, MOUSE_ACT.UP)
    }
    offGesture()
    offKey()
    releaseScreenAwake()
  },
})
