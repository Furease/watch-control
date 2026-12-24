import {
  createWidget,
  deleteWidget,
  widget,
  prop,
  align,
  text_style,
  setStatusBarVisible,
} from '@zos/ui'
import { push } from '@zos/router'
import { COLORS, SCREEN_CENTER } from '../utils/constants'
import { drawWatchCanvas, createIconButton, createPillButton } from '../utils/ui-kit'
import { tapTick, confirmTick } from '../utils/haptic'

Page({
  state: {
    dynamicWidgets: [],
    devices: [],
    statusText: 'Standby',
    dotColor: COLORS.INK_DIM,
  },

  onInit() {
    this.app = getApp()
    this.ble = this.app.globalData.ble
    this._onBleStatus = (evt) => {
      if (evt.connected) {
        this.app.globalData.savePcTarget(evt.mac, evt.name)
        this.state.statusText = evt.name || 'Windows PC'
        this.state.dotColor = COLORS.ONLINE
        confirmTick()
      } else if (evt.connecting) {
        this.state.statusText = 'Connecting...'
        this.state.dotColor = COLORS.ACCENT
      } else if (evt.scanning) {
        this.state.statusText = 'Scanning BLE'
        this.state.dotColor = COLORS.ACCENT
      } else if (evt.state === 'error') {
        this.state.statusText = evt.message || 'BLE Error'
        this.state.dotColor = COLORS.ACCENT
      } else {
        this.state.statusText = 'Standby'
        this.state.dotColor = COLORS.INK_DIM
      }
      this.renderBody()
    }
    this.ble.addStatusListener(this._onBleStatus)
  },

  build() {
    setStatusBarVisible(false)
    this.bezel = drawWatchCanvas(COLORS.HAIRLINE, 2)

    // Minimalist top status indicator: tiny 8px hardware pip + tracked label
    this.statusDot = createWidget(widget.CIRCLE, {
      center_x: 158,
      center_y: 48,
      radius: 4,
      color: this.ble.connected ? COLORS.ONLINE : this.state.dotColor,
    })
    this.statusDot.setEnable(false)

    this.statusLabel = createWidget(widget.TEXT, {
      x: 170,
      y: 34,
      w: 176,
      h: 28,
      text: this.ble.connected ? this.ble.connectedName : this.state.statusText,
      text_size: 18,
      color: COLORS.INK_SOFT,
      align_h: align.LEFT,
      align_v: align.CENTER_V,
      text_style: text_style.ELLIPSIS,
    })
    this.statusLabel.setEnable(false)

    this.renderBody()
  },

  clearDynamic() {
    for (let i = 0; i < this.state.dynamicWidgets.length; i++) {
      try {
        deleteWidget(this.state.dynamicWidgets[i])
      } catch (e) {}
    }
    this.state.dynamicWidgets = []
  },

  add(type, opts) {
    const w = createWidget(type, opts)
    this.state.dynamicWidgets.push(w)
    return w
  },

  renderBody() {
    const isConnected = this.ble.connected
    const isBusy = this.ble.scanning || this.ble.connecting

    try {
      this.bezel.setProperty(prop.MORE, {
        color: isBusy ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      this.statusDot.setProperty(prop.MORE, {
        color: isConnected ? COLORS.ONLINE : this.state.dotColor,
      })
      this.statusLabel.setProperty(prop.MORE, {
        text: isConnected ? this.ble.connectedName : this.state.statusText,
        color: isConnected ? COLORS.INK : COLORS.INK_SOFT,
      })
    } catch (e) {}

    this.clearDynamic()

    if (isConnected) {
      this.renderConnectedDial()
    } else {
      this.renderConnectView()
    }
  },

  renderConnectedDial() {
    // 5 symmetrical circular instrument dials in a balanced 2 + 3 cluster inside 466x466 round face
    const dials = [
      { label: 'Pad', icon: 'icons/touchpad.png', x: 112, y: 94, url: 'page/touchpad', accent: false },
      { label: 'Gyro', icon: 'icons/gyro.png', x: 246, y: 94, url: 'page/gyro', accent: false },
      { label: 'Slides', icon: 'icons/slides.png', x: 50, y: 224, url: 'page/presentation', accent: false },
      { label: 'VR', icon: 'icons/vr.png', x: 179, y: 224, url: 'page/vr', accent: true },
      { label: 'Media', icon: 'icons/media.png', x: 308, y: 224, url: 'page/media', accent: false },
    ]

    for (let i = 0; i < dials.length; i++) {
      const d = dials[i]
      const size = 108

      this.add(widget.BUTTON, {
        x: d.x,
        y: d.y,
        w: size,
        h: size,
        radius: 54,
        normal_color: d.accent ? COLORS.SURFACE_ELEV : COLORS.SURFACE,
        press_color: COLORS.SURFACE_PRESS,
        text: '',
        click_func: () => {
          push({ url: d.url })
        },
      })

      const ring = this.add(widget.STROKE_RECT, {
        x: d.x,
        y: d.y,
        w: size,
        h: size,
        radius: 54,
        line_width: d.accent ? 2 : 1,
        color: d.accent ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      ring.setEnable(false)

      const img = this.add(widget.IMG, {
        x: d.x + 32,
        y: d.y + 18,
        src: d.icon,
      })
      img.setEnable(false)

      const txt = this.add(widget.TEXT, {
        x: d.x + 8,
        y: d.y + 68,
        w: size - 16,
        h: 24,
        text: d.label,
        text_size: 16,
        color: d.accent ? COLORS.INK : COLORS.INK_SOFT,
        align_h: align.CENTER_H,
        align_v: align.CENTER_V,
      })
      txt.setEnable(false)
    }

    // Bottom quiet utility bar: Sensitivity step + Disconnect icon
    const sens = this.app.globalData.getSensitivity()
    createPillButton({
      x: 132,
      y: 374,
      w: 118,
      h: 46,
      text: sens.label,
      textSize: 18,
      textColor: COLORS.INK,
      onClick: () => {
        this.app.globalData.cycleSensitivity()
        this.renderBody()
      },
      collector: this.state.dynamicWidgets,
    })

    createIconButton({
      x: 262,
      y: 374,
      w: 72,
      h: 46,
      radius: 23,
      icon: 'icons/power.png',
      iconSize: 24,
      onClick: () => {
        tapTick()
        this.ble.disconnect()
      },
      collector: this.state.dynamicWidgets,
    })
  },

  renderConnectView() {
    const savedMac = this.app.globalData.savedMac
    const savedName = this.app.globalData.savedName
    let curY = 92

    // Saved PC quick-reconnect card
    if (savedMac) {
      this.add(widget.BUTTON, {
        x: 68,
        y: curY,
        w: 330,
        h: 64,
        radius: 32,
        normal_color: COLORS.SURFACE_ELEV,
        press_color: COLORS.SURFACE_PRESS,
        text: '',
        click_func: () => {
          this.ble.connect(savedMac, savedName)
        },
      })

      const cardRing = this.add(widget.STROKE_RECT, {
        x: 68,
        y: curY,
        w: 330,
        h: 64,
        radius: 32,
        line_width: 1,
        color: COLORS.HAIRLINE,
      })
      cardRing.setEnable(false)

      const btImg = this.add(widget.IMG, {
        x: 90,
        y: curY + 19,
        src: 'icons/bt.png',
      })
      btImg.setEnable(false)

      const nameTxt = this.add(widget.TEXT, {
        x: 126,
        y: curY + 10,
        w: 214,
        h: 24,
        text: savedName || 'Windows PC',
        text_size: 19,
        color: COLORS.INK,
        align_h: align.LEFT,
        align_v: align.CENTER_V,
        text_style: text_style.ELLIPSIS,
      })
      nameTxt.setEnable(false)

      const macTxt = this.add(widget.TEXT, {
        x: 126,
        y: curY + 34,
        w: 214,
        h: 20,
        text: savedMac,
        text_size: 14,
        color: COLORS.INK_DIM,
        align_h: align.LEFT,
        align_v: align.CENTER_V,
      })
      macTxt.setEnable(false)

      const pip = this.add(widget.CIRCLE, {
        center_x: 368,
        center_y: curY + 32,
        radius: 6,
        color: COLORS.ACCENT,
      })
      pip.setEnable(false)

      curY += 76
    }

    // Single primary Signal Orange Scan action (or subtle bordered Stop while scanning)
    const isScanning = this.ble.scanning
    createPillButton({
      x: 133,
      y: curY,
      w: 200,
      h: 50,
      text: isScanning ? 'Stop Scan' : 'Scan PC',
      textSize: 19,
      textColor: COLORS.INK,
      normalColor: isScanning ? COLORS.SURFACE_ELEV : COLORS.ACCENT,
      pressColor: isScanning ? COLORS.SURFACE_PRESS : COLORS.ACCENT_PRESS,
      borderColor: isScanning ? COLORS.ACCENT : null,
      borderWidth: isScanning ? 1 : 0,
      onClick: () => {
        if (this.ble.scanning) {
          this.ble.stopScan()
          this.renderBody()
        } else {
          this.state.devices = []
          this.ble.startScan((list) => {
            this.state.devices = list
            this.renderBody()
          })
        }
      },
      collector: this.state.dynamicWidgets,
    })

    curY += 64

    if (this.state.devices.length === 0) {
      const hint = this.add(widget.TEXT, {
        x: 78,
        y: curY + 14,
        w: 310,
        h: 82,
        text: isScanning
          ? 'Mencari WatchControlServer\ndi sekitar...'
          : 'Jalankan WatchControlServer\ndi PC, lalu tekan Scan PC.',
        text_size: 17,
        color: COLORS.INK_DIM,
        align_h: align.CENTER_H,
        align_v: align.CENTER_V,
        text_style: text_style.WRAP,
      })
      hint.setEnable(false)
      return
    }

    // Clean stacked obsidian device pills
    const maxShown = savedMac ? 2 : 3
    const shown = this.state.devices.slice(0, maxShown)
    for (let i = 0; i < shown.length; i++) {
      const dev = shown[i]
      const rowY = curY + i * 64

      this.add(widget.BUTTON, {
        x: 68,
        y: rowY,
        w: 330,
        h: 56,
        radius: 22,
        normal_color: COLORS.SURFACE,
        press_color: COLORS.SURFACE_PRESS,
        text: '',
        click_func: () => {
          this.ble.connect(dev.mac, dev.name)
        },
      })

      const rowBorder = this.add(widget.STROKE_RECT, {
        x: 68,
        y: rowY,
        w: 330,
        h: 56,
        radius: 22,
        line_width: 1,
        color: dev.hasService ? COLORS.ACCENT : COLORS.HAIRLINE,
      })
      rowBorder.setEnable(false)

      const dot = this.add(widget.CIRCLE, {
        center_x: 92,
        center_y: rowY + 28,
        radius: 4,
        color: dev.hasService ? COLORS.ACCENT : COLORS.INK_DIM,
      })
      dot.setEnable(false)

      const devTitle = this.add(widget.TEXT, {
        x: 108,
        y: rowY + 7,
        w: 205,
        h: 22,
        text: dev.name,
        text_size: 17,
        color: COLORS.INK,
        align_h: align.LEFT,
        align_v: align.CENTER_V,
        text_style: text_style.ELLIPSIS,
      })
      devTitle.setEnable(false)

      const devMac = this.add(widget.TEXT, {
        x: 108,
        y: rowY + 30,
        w: 205,
        h: 18,
        text: dev.mac,
        text_size: 13,
        color: COLORS.INK_DIM,
        align_h: align.LEFT,
        align_v: align.CENTER_V,
      })
      devMac.setEnable(false)

      const rssiTxt = this.add(widget.TEXT, {
        x: 318,
        y: rowY + 14,
        w: 64,
        h: 28,
        text: dev.rssi + '',
        text_size: 15,
        color: COLORS.INK_SOFT,
        align_h: align.RIGHT,
        align_v: align.CENTER_V,
      })
      rssiTxt.setEnable(false)
    }
  },

  onDestroy() {
    if (this.ble) {
      this.ble.stopScan()
      this.ble.removeStatusListener(this._onBleStatus)
    }
  },
})
