export const SCREEN_SIZE = 466
export const SCREEN_CENTER = 233

export const BLE_UUIDS = {
  SERVICE: '7a657070-5743-4f4e-5452-4f4c00000001',
  CMD_CHAR: '7a657070-5743-4f4e-5452-4f4c00000002',
  STATUS_CHAR: '7a657070-5743-4f4e-5452-4f4c00000003',
  CCCD: '2902',
}

export const OPCODE = {
  MOUSE_MOVE: 0x01,
  MOUSE_BUTTON: 0x02,
  MOUSE_SCROLL: 0x03,
  PRESENT_CMD: 0x04,
  MEDIA_CMD: 0x05,
  GYRO_DELTA: 0x06,
  IMU_6DOF: 0x07,
  PING: 0x0f,
}

export const MOUSE_BTN = {
  LEFT: 0,
  RIGHT: 1,
  MIDDLE: 2,
}

export const MOUSE_ACT = {
  CLICK: 0,
  DOWN: 1,
  UP: 2,
  DOUBLE_CLICK: 3,
}

export const PRESENT_CMD = {
  NEXT_SLIDE: 0x01,
  PREV_SLIDE: 0x02,
  START_SLIDESHOW: 0x03,
  START_CURRENT: 0x04,
  EXIT_SLIDESHOW: 0x05,
  BLACK_SCREEN: 0x06,
}

export const MEDIA_CMD = {
  PLAY_PAUSE: 0x01,
  NEXT_TRACK: 0x02,
  PREV_TRACK: 0x03,
  VOL_UP: 0x04,
  VOL_DOWN: 0x05,
  MUTE: 0x06,
}

export const SENSITIVITY_PRESETS = [
  { label: '1.0×', value: 1.0 },
  { label: '1.5×', value: 1.5 },
  { label: '2.2×', value: 2.2 },
]

// Industrial hardware monochrome palette + single Signal Orange functional accent
export const COLORS = {
  BG: 0x000000,
  SURFACE: 0x121215,
  SURFACE_ELEV: 0x1b1b20,
  SURFACE_PRESS: 0x282830,
  HAIRLINE: 0x2a2a32,
  HAIRLINE_SUB: 0x1e1e24,
  INK: 0xf5f5f7,
  INK_SOFT: 0xb8b8c0,
  INK_DIM: 0x6c6c75,
  ACCENT: 0xff5c00,
  ACCENT_PRESS: 0xcc4a00,
  ONLINE: 0x30d158,
}
