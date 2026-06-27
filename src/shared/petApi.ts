export interface PetAPI {
  app: {
    getVersion: () => Promise<string>
  }
  window: {
    show: () => void
    hide: () => void
    quit: () => void
    setIgnoreMouseEvents: (ignore: boolean) => void
    startDrag: () => void
    stopDrag: () => void
  }
}

