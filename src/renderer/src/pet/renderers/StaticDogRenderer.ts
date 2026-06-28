import 'pixi.js/unsafe-eval'
import { Application, Assets, Container, Graphics, loadTextures, Sprite, Texture } from 'pixi.js'
import type { PetAction, PetState } from '../core/petState'
import type { PetRenderer } from './PetRenderer'
import boneUrl from '../../assets/dog/bone.png'
import errorUrl from '../../assets/dog/error.png'
import happyUrl from '../../assets/dog/happy.png'
import idleUrl from '../../assets/dog/idle.png'
import jumpUrl from '../../assets/dog/jump.png'
import playBowUrl from '../../assets/dog/play_bow.png'
import playUrl from '../../assets/dog/play.png'
import runUrl from '../../assets/dog/run.png'
import shyUrl from '../../assets/dog/shy.png'
import sleepyUrl from '../../assets/dog/sleepy.png'
import thinkingUrl from '../../assets/dog/thinking.png'
import touchUrl from '../../assets/dog/touch.png'
import waveUrl from '../../assets/dog/wave.png'
import workingUrl from '../../assets/dog/working.png'
import yawnSleepyUrl from '../../assets/dog/yawn_sleepy.png'

const STATE_ASSET_URLS: Record<PetState, string> = {
  idle: idleUrl,
  happy: happyUrl,
  sleepy: sleepyUrl,
  thinking: thinkingUrl,
  working: workingUrl,
  error: errorUrl
}

const ACTION_ASSET_URLS: Record<PetAction, string> = {
  tap: touchUrl,
  jump: jumpUrl,
  wave: waveUrl,
  play: playUrl,
  playBow: playBowUrl,
  sleep: yawnSleepyUrl,
  run: runUrl,
  bone: boneUrl,
  shy: shyUrl
}

const ACTION_DURATIONS_MS: Record<PetAction, number> = {
  tap: 850,
  jump: 950,
  wave: 1000,
  play: 1200,
  playBow: 1200,
  sleep: 1400,
  run: 1100,
  bone: 1300,
  shy: 1100
}

export class StaticDogRenderer implements PetRenderer {
  private app: Application | null = null
  private root = new Container()
  private sprite: Sprite | null = null
  private fallback: Container | null = null
  private state: PetState = 'idle'
  private elapsed = 0
  private actionUntil = 0
  private action: PetAction | null = null
  private actionToken = 0
  private actionRestoreTimer: number | null = null

  constructor(private readonly host: HTMLElement) {}

  async load(): Promise<void> {
    // Electron's strict CSP (script-src 'self') blocks PIXI's default
    // blob-based image-decoding worker, which would make every texture fail
    // to load and fall back to the placeholder drawing. Decode on the main
    // thread instead.
    if (loadTextures.config) {
      loadTextures.config.preferWorkers = false
    }

    this.app = new Application()
    await this.app.init({
      resizeTo: this.host,
      backgroundAlpha: 0,
      antialias: true,
      autoDensity: true,
      resolution: Math.min(window.devicePixelRatio || 1, 2)
    })

    this.host.appendChild(this.app.canvas)
    this.app.stage.addChild(this.root)
    this.app.ticker.add((ticker) => this.update(ticker.deltaMS / 1000))
    await this.setTextureForState('idle')
  }

  setState(state: PetState): void {
    this.state = state
    if (!this.action) {
      void this.setTextureForState(state)
    }
  }

  playAction(action: PetAction): void {
    this.clearActionRestoreTimer()
    this.action = action
    this.actionUntil = this.elapsed + ACTION_DURATIONS_MS[action] / 1000

    const token = ++this.actionToken
    void this.setTextureFromUrl(ACTION_ASSET_URLS[action], token)
    this.actionRestoreTimer = window.setTimeout(() => {
      if (token !== this.actionToken) return
      this.action = null
      this.actionUntil = 0
      this.actionRestoreTimer = null
      void this.setTextureForState(this.state)
    }, ACTION_DURATIONS_MS[action])
  }

  destroy(): void {
    this.clearActionRestoreTimer()
    this.app?.destroy(true)
    this.app = null
  }

  private async setTextureForState(state: PetState): Promise<void> {
    const texture = await this.loadTexture([STATE_ASSET_URLS[state], STATE_ASSET_URLS.idle])

    if (!texture) {
      this.showFallback()
      return
    }

    this.fallback?.destroy()
    this.fallback = null

    if (!this.sprite) {
      this.sprite = new Sprite(texture)
      this.sprite.anchor.set(0.5, 0.82)
      this.root.addChild(this.sprite)
    } else {
      this.sprite.texture = texture
    }

    this.layout()
  }

  private async setTextureFromUrl(src: string, actionToken?: number): Promise<void> {
    const texture = await this.loadTexture([src, STATE_ASSET_URLS[this.state], STATE_ASSET_URLS.idle])

    if (actionToken !== undefined && actionToken !== this.actionToken) {
      return
    }

    if (!texture) {
      this.showFallback()
      return
    }

    this.fallback?.destroy()
    this.fallback = null

    if (!this.sprite) {
      this.sprite = new Sprite(texture)
      this.sprite.anchor.set(0.5, 0.82)
      this.root.addChild(this.sprite)
    } else {
      this.sprite.texture = texture
    }

    this.layout()
  }

  private async loadTexture(sources: string[]): Promise<Texture | null> {
    const candidates = Array.from(new Set(sources))

    for (const src of candidates) {
      try {
        const texture = await Assets.load<Texture>(src)
        if (texture) return texture
      } catch (error) {
        console.warn(`Failed to load dog asset: ${src}`, error)
      }
    }

    return null
  }

  private clearActionRestoreTimer(): void {
    if (this.actionRestoreTimer !== null) {
      window.clearTimeout(this.actionRestoreTimer)
      this.actionRestoreTimer = null
    }
  }

  private showFallback(): void {
    if (!this.fallback) {
      this.sprite?.destroy()
      this.sprite = null
      this.fallback = this.createFallbackDog()
      this.root.addChild(this.fallback)
      try {
        console.warn('Using fallback dog drawing because no dog image asset could be loaded.')
      } catch {
        // no-op
      }
    }

    this.layout()
  }

  private createFallbackDog(): Container {
    const dog = new Container()
    const body = new Graphics()

    body.circle(0, -18, 52).fill(0xf5eee4)
    body.circle(-34, -52, 22).fill(0x8b6d53)
    body.circle(34, -52, 22).fill(0x8b6d53)
    body.circle(-18, -24, 5).fill(0x111827)
    body.circle(18, -24, 5).fill(0x111827)
    body.circle(0, -8, 6).fill(0x111827)
    body.roundRect(-13, 4, 26, 10, 5).fill(0xf0b7b7)
    body.circle(-36, 24, 11).fill(0xe6d8c8)
    body.circle(36, 24, 11).fill(0xe6d8c8)

    dog.addChild(body)
    return dog
  }

  private update(deltaSeconds: number): void {
    this.elapsed += deltaSeconds
    this.layout()
  }

  private layout(): void {
    if (!this.app) return

    const width = this.app.renderer.width / this.app.renderer.resolution
    const height = this.app.renderer.height / this.app.renderer.resolution
    const breathe = Math.sin(this.elapsed * Math.PI * 2 * 0.8)
    const actionProgress = Math.max(0, this.actionUntil - this.elapsed)

    let yOffset = breathe * 4
    let rotation = 0

    if (actionProgress > 0 && this.action) {
      const t = actionProgress / (ACTION_DURATIONS_MS[this.action] / 1000)
      const pulse = Math.sin(t * Math.PI)
      if (this.action === 'tap' || this.action === 'jump') {
        yOffset -= pulse * 24
      }
      if (this.action === 'wave' || this.action === 'play' || this.action === 'playBow') {
        rotation = Math.sin(this.elapsed * 40) * 0.08
      }
      if (this.action === 'run') {
        yOffset += Math.sin(this.elapsed * 42) * 4
        rotation = Math.sin(this.elapsed * 32) * 0.04
      }
    }

    const target = this.sprite ?? this.fallback
    if (!target) return

    target.x = width / 2
    target.y = height * 0.84 + yOffset
    target.rotation = rotation

    const baseScale = this.sprite
      ? Math.min((width * 0.72) / this.sprite.texture.width, (height * 0.72) / this.sprite.texture.height)
      : Math.min(width, height) / 160

    target.scale.set(baseScale)
  }
}
