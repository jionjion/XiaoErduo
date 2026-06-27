import { BrowserWindow, Menu, Tray, app, nativeImage, type NativeImage } from 'electron'

function createTrayIcon(): NativeImage {
  const svg = [
    '<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">',
    '<rect width="32" height="32" rx="8" fill="#f4f0e8"/>',
    '<circle cx="16" cy="17" r="9" fill="#6b4f3a"/>',
    '<circle cx="12" cy="15" r="1.5" fill="#111827"/>',
    '<circle cx="20" cy="15" r="1.5" fill="#111827"/>',
    '<path d="M15 19h2l-1 1.5z" fill="#111827"/>',
    '<path d="M9 9l-4 6 6-1zM23 9l4 6-6-1z" fill="#6b4f3a"/>',
    '</svg>'
  ].join('')

  return nativeImage.createFromDataURL(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`)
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
