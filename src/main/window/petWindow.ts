import { BrowserWindow, shell } from 'electron'
import { join } from 'node:path'
import { readConfig, savePetWindowBounds } from '../config/store'

export function createPetWindow(): BrowserWindow {
  const config = readConfig().petWindow

  const window = new BrowserWindow({
    width: config.width,
    height: config.height,
    x: config.x,
    y: config.y,
    frame: false,
    transparent: true,
    resizable: false,
    skipTaskbar: true,
    hasShadow: false,
    alwaysOnTop: config.alwaysOnTop,
    backgroundColor: '#00000000',
    show: false,
    webPreferences: {
      preload: join(__dirname, '../preload/index.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: false
    }
  })

  window.setAlwaysOnTop(config.alwaysOnTop, 'floating')
  window.setVisibleOnAllWorkspaces(true, { visibleOnFullScreen: true })

  window.once('ready-to-show', () => {
    window.show()
  })

  window.on('move', () => savePetWindowBounds(window))
  window.on('close', () => savePetWindowBounds(window))

  window.webContents.setWindowOpenHandler((details) => {
    shell.openExternal(details.url)
    return { action: 'deny' }
  })

  if (process.env.ELECTRON_RENDERER_URL) {
    window.loadURL(process.env.ELECTRON_RENDERER_URL)
  } else {
    window.loadFile(join(__dirname, '../renderer/index.html'))
  }

  return window
}
