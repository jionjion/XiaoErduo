import { app, BrowserWindow } from 'electron'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'

export interface PetWindowConfig {
  x?: number
  y?: number
  width: number
  height: number
  alwaysOnTop: boolean
}

export interface AppConfig {
  petWindow: PetWindowConfig
}

const DEFAULT_CONFIG: AppConfig = {
  petWindow: {
    width: 260,
    height: 260,
    alwaysOnTop: true
  }
}

let cache: AppConfig | null = null

function configPath(): string {
  return join(app.getPath('userData'), 'settings.json')
}

function mergeConfig(config: Partial<AppConfig>): AppConfig {
  return {
    petWindow: {
      ...DEFAULT_CONFIG.petWindow,
      ...config.petWindow
    }
  }
}

export function readConfig(): AppConfig {
  if (cache) return cache

  const file = configPath()
  if (!existsSync(file)) {
    cache = DEFAULT_CONFIG
    return cache
  }

  try {
    const parsed = JSON.parse(readFileSync(file, 'utf8')) as Partial<AppConfig>
    cache = mergeConfig(parsed)
  } catch {
    cache = DEFAULT_CONFIG
  }

  return cache
}

export function writeConfig(config: AppConfig): void {
  const file = configPath()
  mkdirSync(dirname(file), { recursive: true })
  writeFileSync(file, JSON.stringify(config, null, 2), 'utf8')
  cache = config
}

export function savePetWindowBounds(window: BrowserWindow): void {
  const bounds = window.getBounds()
  const current = readConfig()
  writeConfig({
    ...current,
    petWindow: {
      ...current.petWindow,
      x: bounds.x,
      y: bounds.y,
      width: bounds.width,
      height: bounds.height
    }
  })
}

