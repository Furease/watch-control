import { createWidget, widget, setStatusBarVisible } from '@zos/ui'
import { back } from '@zos/router'
import {
  onKey,
  offKey,
  onGesture,
  offGesture,
  KEY_EVENT_CLICK,
  KEY_EVENT_LONG_PRESS,
} from '@zos/interaction'
import { COLORS, SCREEN_CENTER, MEDIA_CMD } from '../utils/constants'
import { drawWatchCanvas, createIconButton, createPillButton } from '../utils/ui-kit'
import {
  tapTick,
  keepScreenAwake,
  releaseScreenAwake,
  isTopPhysicalKey,
  isBottomPhysicalKey,
} from '../utils/haptic'

Page({
  onInit() {
    this.app = getApp()
    this.ble = this.app.globalData.ble
    keepScreenAwake(180)

    onGesture({
      callback: () => true,
    })

    onKey({
      callback: (key, keyEvent) => {
        if (isTopPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendMediaCmd(MEDIA_CMD.VOL_UP)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            back()
            return true
          }
        }
        if (isBottomPhysicalKey(key)) {
          if (keyEvent === KEY_EVENT_CLICK) {
            this.ble.sendMediaCmd(MEDIA_CMD.VOL_DOWN)
            return true
          }
          if (keyEvent === KEY_EVENT_LONG_PRESS) {
            this.ble.sendMediaCmd(MEDIA_CMD.MUTE)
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

    // Top arc: Back circle + Volume Up pill
    createIconButton({
      x: 130,
      y: 32,
      w: 46,
      h: 46,
      icon: 'icons/back.png',
      iconSize: 24,
      onClick: () => back(),
    })

    createPillButton({
      x: 190,
      y: 32,
      w: 142,
      h: 46,
      text: 'VOL',
      textSize: 17,
      textColor: COLORS.INK_SOFT,
      icon: 'icons/vol_up.png',
      iconSize: 24,
      onClick: () => {
        this.ble.sendMediaCmd(MEDIA_CMD.VOL_UP)
      },
    })

    // Center Radial Hi-Fi Transport Deck
    createIconButton({
      x: 34,
      y: 193,
      w: 80,
      h: 80,
      radius: 40,
      icon: 'icons/prev.png',
      iconSize: 30,
      onClick: () => {
        this.ble.sendMediaCmd(MEDIA_CMD.PREV_TRACK)
      },
    })

    // Subtle concentric halo around hero Play/Pause dial
    const halo = createWidget(widget.ARC, {
      x: SCREEN_CENTER - 90,
      y: SCREEN_CENTER - 90,
      w: 180,
      h: 180,
      radius: 90,
      start_angle: 0,
      end_angle: 360,
      line_width: 1,
      color: COLORS.HAIRLINE,
    })
    halo.setEnable(false)

    // Hero Signal Orange circular Play/Pause dial
    createIconButton({
      x: SCREEN_CENTER - 76,
      y: SCREEN_CENTER - 76,
      w: 152,
      h: 152,
      radius: 76,
      icon: 'icons/play_pause.png',
      iconSize: 48,
      normalColor: COLORS.ACCENT,
      pressColor: COLORS.ACCENT_PRESS,
      borderColor: null,
      borderWidth: 0,
      onClick: () => {
        tapTick()
        this.ble.sendMediaCmd(MEDIA_CMD.PLAY_PAUSE)
      },
    })

    createIconButton({
      x: 352,
      y: 193,
      w: 80,
      h: 80,
      radius: 40,
      icon: 'icons/next.png',
      iconSize: 30,
      onClick: () => {
        this.ble.sendMediaCmd(MEDIA_CMD.NEXT_TRACK)
      },
    })

    // Bottom arc: Volume Down pill + Mute icon button
    createPillButton({
      x: 118,
      y: 370,
      w: 142,
      h: 48,
      text: 'VOL',
      textSize: 17,
      textColor: COLORS.INK_SOFT,
      icon: 'icons/vol_down.png',
      iconSize: 24,
      onClick: () => {
        this.ble.sendMediaCmd(MEDIA_CMD.VOL_DOWN)
      },
    })

    createIconButton({
      x: 274,
      y: 370,
      w: 74,
      h: 48,
      radius: 24,
      icon: 'icons/mute.png',
      iconSize: 24,
      onClick: () => {
        this.ble.sendMediaCmd(MEDIA_CMD.MUTE)
      },
    })
  },

  onDestroy() {
    offGesture()
    offKey()
    releaseScreenAwake()
  },
})
