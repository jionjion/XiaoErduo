import 'pixi.js/unsafe-eval'
import { Application, Assets, Container, loadTextures, Sprite, Texture } from 'pixi.js'
import type { PetAction, PetState } from '../core/petState'
import type { PetRenderer } from './PetRenderer'
import bodyUrl from '../../assets/dog/layered/body.png'
import eyesClosedUrl from '../../assets/dog/layered/eyes_closed.png'
import eyesOpenUrl from '../../assets/dog/layered/eyes_open.png'
import headUrl from '../../assets/dog/layered/head.png'
import leftEarUrl from '../../assets/dog/layered/left_ear.png'
import mouthHappyUrl from '../../assets/dog/layered/mouth_happy.png'
import mouthIdleUrl from '../../assets/dog/layered/mouth_idle.png'
import rightEarUrl from '../../assets/dog/layered/right_ear.png'
import shadowUrl from '../../assets/dog/layered/shadow.png'
import tailUrl from '../../assets/dog/layered/tail.png'

type SpriteName =
  | 'shadow'
  | 'tail'
  | 'body'
  | 'leftEar'
  | 'rightEar'
  | 'head'
  | 'eyesOpen'
  | 'eyesClosed'
  | 'mouthIdle'
  | 'mouthHappy'

const TEXTURE_URLS: Record<SpriteName, string> = {
  shadow: shadowUrl,
  tail: tailUrl,
  body: bodyUrl,
  leftEar: leftEarUrl,
  rightEar: rightEarUrl,
  head: headUrl,
  eyesOpen: eyesOpenUrl,
  eyesClosed: eyesClosedUrl,
  mouthIdle: mouthIdleUrl,
  mouthHappy: mouthHappyUrl
}

const ACTION_DURATIONS_MS: Record<PetAction, number> = {
  tap: 750,
  jump: 900,
  wave: 900,
  play: 1000,
  playBow: 1000,
  sleep: 1200,
  run: 900,
  bone: 1000,
  shy: 1000
}

export class LayeredDogRenderer implements PetRenderer {
  private app: Application | null = null
  private root = new Container()
  private bodyGroup = new Container()
  private headGroup = new Container()
  private sprites = new Map<SpriteName, Sprite>()
  private state: PetState = 'idle'
  private action: PetAction | null = null
  private actionUntil = 0
  private actionToken = 0
  private actionRestoreTimer: number | null = null
  private elapsed = 0
  private pointerX = 0
  private pointerY = 0

  constructor(private readonly host: HTMLElement) {}

  async load(): Promise<void> {
    // Electron 的严格 CSP 会拦截 PIXI 默认的 blob worker 图片解码。
    // 这里强制主线程解码，避免素材加载失败后退回占位图。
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
    await this.loadSprites()
    this.assemble()
    this.host.addEventListener('pointermove', this.handlePointerMove)
    this.host.addEventListener('pointerleave', this.handlePointerLeave)
    this.app.ticker.add((ticker) => this.update(ticker.deltaMS / 1000))
  }

  setState(state: PetState): void {
    this.state = state
    this.applyFace()
  }

  playAction(action: PetAction): void {
    this.clearActionRestoreTimer()
    this.action = action
    this.actionUntil = this.elapsed + ACTION_DURATIONS_MS[action] / 1000
    this.applyFace()

    const token = ++this.actionToken
    this.actionRestoreTimer = window.setTimeout(() => {
      if (token !== this.actionToken) return
      this.action = null
      this.actionUntil = 0
      this.actionRestoreTimer = null
      this.applyFace()
    }, ACTION_DURATIONS_MS[action])
  }

  destroy(): void {
    this.clearActionRestoreTimer()
    this.host.removeEventListener('pointermove', this.handlePointerMove)
    this.host.removeEventListener('pointerleave', this.handlePointerLeave)
    this.app?.destroy(true)
    this.app = null
  }

  private async loadSprites(): Promise<void> {
    const entries = await Promise.all(
      Object.entries(TEXTURE_URLS).map(async ([name, url]) => {
        const texture = await Assets.load<Texture>(url)
        return [name as SpriteName, new Sprite(texture)] as const
      })
    )

    entries.forEach(([name, sprite]) => {
      sprite.anchor.set(0.5)
      this.sprites.set(name, sprite)
    })
  }

  private assemble(): void {
    if (!this.app) return

    this.app.stage.addChild(this.root)
    this.root.addChild(this.part('shadow'))
    this.root.addChild(this.part('tail'))
    this.root.addChild(this.bodyGroup)
    this.root.addChild(this.headGroup)

    this.bodyGroup.addChild(this.part('body'))
    this.headGroup.addChild(this.part('leftEar'))
    this.headGroup.addChild(this.part('rightEar'))
    this.headGroup.addChild(this.part('head'))
    this.headGroup.addChild(this.part('eyesOpen'))
    this.headGroup.addChild(this.part('eyesClosed'))
    this.headGroup.addChild(this.part('mouthIdle'))
    this.headGroup.addChild(this.part('mouthHappy'))

    this.layoutParts()
    this.applyFace()
  }

  private layoutParts(): void {
    // 调参入口：place(name, x, y, width)。
    // x/y 是部件在所属容器里的相对位置，width 是部件显示宽度。
    // head / eyes / mouth / ears 属于 headGroup；body 属于 bodyGroup。
    // shadow / tail 是 root 里的全局部件。
    this.place('shadow', 256, 450, 320)
    this.place('tail', 130, 380, 92)
    this.place('body', 0, 0, 240)
    this.place('leftEar', 128, 0, 112)
    this.place('rightEar', -128, 0, 112)
    this.place('head', 0, -40, 280)
    this.place('eyesOpen', 0, -30, 166)
    this.place('eyesClosed', 0, -30, 166)
    this.place('mouthIdle', 0, 26, 66)
    this.place('mouthHappy', 0, 40, 88)

    // 组坐标决定整体骨架：身体太高/太低调 bodyGroup，头太高/太低调 headGroup。
    // 头重脚轻时，通常降低 headGroup.y 或增大 body 的 width 会更自然。
    this.bodyGroup.position.set(256, 356)
    this.headGroup.position.set(256, 218)
  }

  private place(name: SpriteName, x: number, y: number, width: number): void {
    const sprite = this.part(name)
    sprite.position.set(x, y)
    sprite.scale.set(width / sprite.texture.width)
  }

  private update(deltaSeconds: number): void {
    if (!this.app) return

    this.elapsed += deltaSeconds
    this.layoutRoot()
    this.animate()
  }

  private layoutRoot(): void {
    if (!this.app) return

    const width = this.app.renderer.width / this.app.renderer.resolution
    const height = this.app.renderer.height / this.app.renderer.resolution
    const scale = Math.min(width / 512, height / 512) * 1.08

    this.root.scale.set(scale)
    this.root.position.set(width / 2 - 256 * scale, height / 2 - 256 * scale + 8)
  }

  private animate(): void {
    const idleWave = Math.sin(this.elapsed * Math.PI * 2 * 0.8)
    const slowWave = Math.sin(this.elapsed * Math.PI * 2 * 0.35)
    const actionProgress = Math.max(0, this.actionUntil - this.elapsed)
    const actionPulse =
      actionProgress > 0 && this.action
        ? Math.sin((actionProgress / (ACTION_DURATIONS_MS[this.action] / 1000)) * Math.PI)
        : 0
    const isSleepy = this.state === 'sleepy' || this.action === 'sleep'

    this.bodyGroup.y = 356 + idleWave * 2
    this.headGroup.y = 218 + idleWave * 3 + actionPulse * -8
    this.headGroup.rotation = this.pointerX * 0.06 + slowWave * 0.015

    this.part('tail').rotation =
      Math.sin(this.elapsed * (this.state === 'happy' || this.action ? 16 : 6)) * 0.16
    this.part('leftEar').rotation = -0.05 + slowWave * 0.035 + actionPulse * -0.04
    this.part('rightEar').rotation = 0.05 + slowWave * -0.035 + actionPulse * 0.04

    this.part('eyesOpen').visible = !isSleepy && !this.isBlinking()
    this.part('eyesClosed').visible = isSleepy || this.isBlinking()
  }

  private applyFace(): void {
    const happy =
      this.state === 'happy' ||
      this.action === 'tap' ||
      this.action === 'jump' ||
      this.action === 'wave'
    this.part('mouthIdle').visible = !happy
    this.part('mouthHappy').visible = happy
    this.part('eyesOpen').visible = this.state !== 'sleepy'
    this.part('eyesClosed').visible = this.state === 'sleepy'
  }

  private isBlinking(): boolean {
    const cycle = this.elapsed % 4.2
    return cycle > 3.95
  }

  private part(name: SpriteName): Sprite {
    const sprite = this.sprites.get(name)
    if (!sprite) {
      throw new Error(`Layered dog sprite is not loaded: ${name}`)
    }
    return sprite
  }

  private clearActionRestoreTimer(): void {
    if (this.actionRestoreTimer !== null) {
      window.clearTimeout(this.actionRestoreTimer)
      this.actionRestoreTimer = null
    }
  }

  private handlePointerMove = (event: PointerEvent): void => {
    const rect = this.host.getBoundingClientRect()
    const x = (event.clientX - rect.left) / rect.width
    const y = (event.clientY - rect.top) / rect.height
    this.pointerX = Math.max(-1, Math.min(1, (x - 0.5) * 2))
    this.pointerY = Math.max(-1, Math.min(1, (y - 0.5) * 2))
  }

  private handlePointerLeave = (): void => {
    this.pointerX = 0
    this.pointerY = 0
  }
}
