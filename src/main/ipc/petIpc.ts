import { BrowserWindow, ipcMain, screen } from 'electron'
import { savePetWindowBounds } from '../config/store'

let dragTimer: NodeJS.Timeout | null = null

function stopDrag(window: BrowserWindow | null): void {
  if (dragTimer) {
    clearInterval(dragTimer)
    dragTimer = null
  }

  if (window && !window.isDestroyed()) {
    savePetWindowBounds(window)
  }
}

export function registerPetIpc(getPetWindow: () => BrowserWindow | null): void {
  ipcMain.handle('app:getVersion', () => process.versions.electron)

  ipcMain.on('pet-window:show', () => {
    getPetWindow()?.show()
  })

  ipcMain.on('pet-window:hide', () => {
    getPetWindow()?.hide()
  })

  ipcMain.on('pet-window:quit', () => {
    getPetWindow()?.close()
  })

  ipcMain.on('pet-window:set-ignore-mouse', (_event, ignore: boolean) => {
    getPetWindow()?.setIgnoreMouseEvents(ignore, { forward: true })
  })

  ipcMain.on('pet-window:drag-start', () => {
    const window = getPetWindow()
    if (!window || window.isDestroyed()) return

    stopDrag(window)

    const startBounds = window.getBounds()
    const startCursor = screen.getCursorScreenPoint()

    dragTimer = setInterval(() => {
      if (window.isDestroyed()) {
        stopDrag(null)
        return
      }

      const cursor = screen.getCursorScreenPoint()
      const nextX = startBounds.x + cursor.x - startCursor.x
      const nextY = startBounds.y + cursor.y - startCursor.y
      window.setPosition(nextX, nextY, false)
    }, 16)
  })

  ipcMain.on('pet-window:drag-stop', () => {
    stopDrag(getPetWindow())
  })
}

