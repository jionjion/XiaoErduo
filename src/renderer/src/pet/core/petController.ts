import type { PetAdapter, PetEvent } from '../adapters/PetAdapter'
import { PET_STATE_MESSAGES, type PetAction, type PetState } from './petState'
import type { PetRenderer } from '../renderers/PetRenderer'

export interface PetSnapshot {
  state: PetState
  message: string
}

export class PetController {
  private state: PetState = 'idle'
  private message = PET_STATE_MESSAGES.idle
  private subscribers = new Set<(snapshot: PetSnapshot) => void>()
  private settleTimer: number | null = null

  constructor(
    private readonly renderer: PetRenderer,
    private readonly adapter: PetAdapter
  ) {}

  async start(): Promise<void> {
    await this.renderer.load()
    this.adapter.onEvent((event) => this.handleEvent(event))
    await this.adapter.connect()
    this.publish()
  }

  stop(): void {
    this.clearSettleTimer()
    this.adapter.disconnect()
    this.renderer.destroy()
  }

  subscribe(handler: (snapshot: PetSnapshot) => void): () => void {
    this.subscribers.add(handler)
    handler(this.snapshot())
    return () => this.subscribers.delete(handler)
  }

  setState(state: PetState, message = PET_STATE_MESSAGES[state], settleToIdle = false): void {
    this.clearSettleTimer()
    this.state = state
    this.message = message
    this.renderer.setState(state)
    this.publish()

    if (settleToIdle && state !== 'idle') {
      this.settleTimer = window.setTimeout(() => {
        this.setState('idle')
      }, 2600)
    }
  }

  playAction(action: PetAction, message?: string): void {
    this.renderer.playAction(action)
    if (message) {
      this.message = message
      this.publish()
    }
  }

  async sendMessage(text: string): Promise<void> {
    this.setState('thinking', text)
    await this.adapter.sendMessage(text)
  }

  private handleEvent(event: PetEvent): void {
    switch (event.type) {
      case 'pet.state':
        this.setState(event.state, event.message, event.state !== 'idle')
        break
      case 'pet.action':
        this.playAction(event.action, event.message)
        break
      case 'message':
        this.message = event.text
        this.publish()
        break
      case 'task.started':
        this.setState('working', event.title ?? PET_STATE_MESSAGES.working)
        break
      case 'task.completed':
        this.setState('happy', event.title ? `Done: ${event.title}` : 'Done', true)
        this.playAction('jump')
        break
      case 'task.failed':
        this.setState('error', event.reason ?? PET_STATE_MESSAGES.error, true)
        break
    }
  }

  private snapshot(): PetSnapshot {
    return {
      state: this.state,
      message: this.message
    }
  }

  private publish(): void {
    const snapshot = this.snapshot()
    this.subscribers.forEach((handler) => handler(snapshot))
  }

  private clearSettleTimer(): void {
    if (this.settleTimer !== null) {
      window.clearTimeout(this.settleTimer)
      this.settleTimer = null
    }
  }
}

