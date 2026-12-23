import { Vibrator, VIBRATOR_SCENE_SHORT_LIGHT } from '@zos/sensor'
import {
  setPageBrightTime,
  resetPageBrightTime,
  pauseDropWristScreenOff,
} from '@zos/display'
import {
  KEY_SELECT,
  KEY_HOME,
  KEY_UP,
  KEY_DOWN,
  KEY_BACK,
  KEY_SHORTCUT,
} from '@zos/interaction'

let vibratorInstance = null
let stopTimer = null
let lastBuzzMs = 0
const MIN_HAPTIC_GAP_MS = 120

function getVibrator() {
  if (!vibratorInstance) {
    vibratorInstance = new Vibrator()
  }
  return vibratorInstance
}

function triggerSinglePulse() {
  const now = Date.now()
  if (now - lastBuzzMs < MIN_HAPTIC_GAP_MS) return
  lastBuzzMs = now

  try {
    const v = getVibrator()
    if (stopTimer) {
      clearTimeout(stopTimer)
      stopTimer = null
    }
    v.stop()
    v.setMode(VIBRATOR_SCENE_SHORT_LIGHT)
    v.start()
    // Hard safety stop so the motor can never repeat a second pulse
    stopTimer = setTimeout(() => {
      stopTimer = null
      try {
        v.stop()
      } catch (_) {}
    }, 35)
  } catch (e) {}
}

/**
 * Single crisp 20ms light haptic pulse (guaranteed 1x only).
 */
export function tapTick() {
  triggerSinglePulse()
}

export function confirmTick() {
  triggerSinglePulse()
}

export function buzz() {
  triggerSinglePulse()
}

export function stopBuzz() {
  if (stopTimer) {
    clearTimeout(stopTimer)
    stopTimer = null
  }
  try {
    if (vibratorInstance) {
      vibratorInstance.stop()
    }
  } catch (e) {}
}

export function keepScreenAwake(seconds = 300) {
  try {
    setPageBrightTime({ brightTime: seconds })
  } catch (e) {}
  try {
    pauseDropWristScreenOff({ duration: seconds * 1000 })
  } catch (e) {}
}

export function releaseScreenAwake() {
  try {
    resetPageBrightTime()
  } catch (e) {}
}

export function isTopPhysicalKey(key) {
  return key === KEY_UP || key === KEY_HOME || key === KEY_SELECT
}

export function isBottomPhysicalKey(key) {
  return key === KEY_DOWN || key === KEY_SHORTCUT || key === KEY_BACK
}
