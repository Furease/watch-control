import { createWidget, widget, align } from '@zos/ui'
import { COLORS, SCREEN_SIZE } from './constants'

/**
 * Pure AMOLED black background + subtle perimeter bezel hairline ring (466x466 round).
 * Returns the bezel ARC widget so pages can recolor or animate its sweep.
 */
export function drawWatchCanvas(bezelColor = COLORS.HAIRLINE, lineWidth = 2) {
  const bg = createWidget(widget.FILL_RECT, {
    x: 0,
    y: 0,
    w: SCREEN_SIZE,
    h: SCREEN_SIZE,
    color: COLORS.BG,
  })
  bg.setEnable(false)

  const bezel = createWidget(widget.ARC, {
    x: 4,
    y: 4,
    w: SCREEN_SIZE - 8,
    h: SCREEN_SIZE - 8,
    radius: (SCREEN_SIZE - 8) / 2,
    start_angle: 0,
    end_angle: 360,
    line_width: lineWidth,
    color: bezelColor,
  })
  bezel.setEnable(false)

  return bezel
}

/**
 * Tactile circular or pill button with a crisp hairline stroke and centered PNG icon.
 * Decorative border & icon have setEnable(false) so touch events hit the button cleanly.
 */
export function createIconButton(opts) {
  const {
    x,
    y,
    w,
    h,
    radius = Math.floor(Math.min(w, h) / 2),
    icon,
    iconSize = 24,
    normalColor = COLORS.SURFACE,
    pressColor = COLORS.SURFACE_PRESS,
    borderColor = COLORS.HAIRLINE,
    borderWidth = 1,
    onClick,
    collector,
  } = opts

  const track = (el) => {
    if (collector) collector.push(el)
    return el
  }

  const btn = track(
    createWidget(widget.BUTTON, {
      x,
      y,
      w,
      h,
      radius,
      normal_color: normalColor,
      press_color: pressColor,
      text: '',
      click_func: onClick,
    })
  )

  let border = null
  if (borderColor !== null && borderWidth > 0) {
    border = track(
      createWidget(widget.STROKE_RECT, {
        x,
        y,
        w,
        h,
        radius,
        line_width: borderWidth,
        color: borderColor,
      })
    )
    border.setEnable(false)
  }

  let img = null
  if (icon) {
    img = track(
      createWidget(widget.IMG, {
        x: Math.round(x + (w - iconSize) / 2),
        y: Math.round(y + (h - iconSize) / 2),
        src: icon,
      })
    )
    img.setEnable(false)
  }

  return { btn, border, img }
}

/**
 * Tactile pill button with hairline border and crisp text label (optional leading icon).
 */
export function createPillButton(opts) {
  const {
    x,
    y,
    w,
    h,
    radius = Math.floor(h / 2),
    text = '',
    textSize = 18,
    textColor = COLORS.INK,
    normalColor = COLORS.SURFACE,
    pressColor = COLORS.SURFACE_PRESS,
    borderColor = COLORS.HAIRLINE,
    borderWidth = 1,
    icon = null,
    iconSize = 24,
    onClick,
    collector,
  } = opts

  const track = (el) => {
    if (collector) collector.push(el)
    return el
  }

  const btn = track(
    createWidget(widget.BUTTON, {
      x,
      y,
      w,
      h,
      radius,
      normal_color: normalColor,
      press_color: pressColor,
      color: textColor,
      text_size: textSize,
      text: icon ? '' : text,
      click_func: onClick,
    })
  )

  let border = null
  if (borderColor !== null && borderWidth > 0) {
    border = track(
      createWidget(widget.STROKE_RECT, {
        x,
        y,
        w,
        h,
        radius,
        line_width: borderWidth,
        color: borderColor,
      })
    )
    border.setEnable(false)
  }

  let img = null
  let label = null
  if (icon) {
    const iconX = text ? Math.round(x + 22) : Math.round(x + (w - iconSize) / 2)
    img = track(
      createWidget(widget.IMG, {
        x: iconX,
        y: Math.round(y + (h - iconSize) / 2),
        src: icon,
      })
    )
    img.setEnable(false)

    if (text) {
      label = track(
        createWidget(widget.TEXT, {
          x: iconX + iconSize + 6,
          y,
          w: w - (iconX - x) - iconSize - 22,
          h,
          text,
          text_size: textSize,
          color: textColor,
          align_h: align.CENTER_H,
          align_v: align.CENTER_V,
        })
      )
      label.setEnable(false)
    }
  }

  return { btn, border, img, label }
}
