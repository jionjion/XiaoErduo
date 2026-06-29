import { join } from 'node:path'
import { BrowserWindow, Menu, Tray, app, nativeImage, type NativeImage } from 'electron'

function resolveTrayIconPath(): string {
  // Packaged: resources/ is copied via electron-builder extraResources into
  // process.resourcesPath. Dev: read straight from the project root resources/.
  if (app.isPackaged) {
    return join(process.resourcesPath, 'resources', 'icon.png')
  }
  return join(app.getAppPath(), 'resources', 'icon.png')
}

function createTrayIcon(): NativeImage {
  return nativeImage.createFromPath(resolveTrayIconPath())
}

export function createAppTray(getPetWindow: () => BrowserWindow | null): Tray {
  const tray = new Tray(createTrayIcon())
  tray.setToolTip('XiaoErduo Dog Pet')

  const showPet = (): void => {
    const window = getPetWindow()
    if (!window) return
    window.show()
    window.focus()
  }

  const hidePet = (): void => {
    getPetWindow()?.hide()
  }

  tray.setContextMenu(
    Menu.buildFromTemplate([
      { label: 'Show pet', click: showPet },
      { label: 'Hide pet', click: hidePet },
      { type: 'separator' },
      { label: 'Quit', click: () => app.quit() }
    ])
  )

  tray.on('click', showPet)

  return tray
}
