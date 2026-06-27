import { BrowserWindow, Tray, app, globalShortcut } from 'electron'
import { createPetWindow } from './window/petWindow'
import { createAppTray } from './tray/tray'
import { registerPetIpc } from './ipc/petIpc'

let petWindow: BrowserWindow | null = null
let tray: Tray | null = null

function getPetWindow(): BrowserWindow | null {
  return petWindow
}

function togglePetWindow(): void {
  if (!petWindow) return

  if (petWindow.isVisible()) {
    petWindow.hide()
  } else {
    petWindow.show()
    petWindow.focus()
  }
}

app.whenReady().then(() => {
  petWindow = createPetWindow()
  tray = createAppTray(getPetWindow)
  registerPetIpc(getPetWindow)

  globalShortcut.register('CommandOrControl+Shift+D', togglePetWindow)

  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) {
      petWindow = createPetWindow()
    } else {
      petWindow?.show()
    }
  })
})

app.on('window-all-closed', () => {})

app.on('before-quit', () => {
  globalShortcut.unregisterAll()
  tray?.destroy()
  tray = null
})
