import { contextBridge, ipcRenderer } from 'electron'
import type { PetAPI } from '../shared/petApi'

const petAPI: PetAPI = {
  app: {
    getVersion: (): Promise<string> => ipcRenderer.invoke('app:getVersion')
  },
  window: {
    show: (): void => ipcRenderer.send('pet-window:show'),
    hide: (): void => ipcRenderer.send('pet-window:hide'),
    quit: (): void => ipcRenderer.send('pet-window:quit'),
    setIgnoreMouseEvents: (ignore: boolean): void => ipcRenderer.send('pet-window:set-ignore-mouse', ignore),
    startDrag: (): void => ipcRenderer.send('pet-window:drag-start'),
    stopDrag: (): void => ipcRenderer.send('pet-window:drag-stop')
  }
}

contextBridge.exposeInMainWorld('petAPI', petAPI)
