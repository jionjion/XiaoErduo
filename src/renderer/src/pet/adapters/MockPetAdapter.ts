import type { PetAdapter, PetEvent } from './PetAdapter'

export class MockPetAdapter implements PetAdapter {
  private handler: ((event: PetEvent) => void) | null = null
  private timer: number | null = null
  private index = 0

  private readonly events: PetEvent[] = [
    { type: 'message', text: 'Tap me or drag me around.' },
    { type: 'pet.state', state: 'thinking', message: 'Thinking...' },
    { type: 'pet.state', state: 'working', message: 'Working...' },
    { type: 'task.completed', title: 'Mock task' }
  ]

  async connect(): Promise<void> {
    this.emit({ type: 'message', text: 'I am ready.' })
    this.timer = window.setInterval(() => {
      this.emit(this.events[this.index])
      this.index = (this.index + 1) % this.events.length
    }, 10000)
  }

  disconnect(): void {
    if (this.timer !== null) {
      window.clearInterval(this.timer)
      this.timer = null
    }
  }

  onEvent(handler: (event: PetEvent) => void): void {
    this.handler = handler
  }

  async sendMessage(text: string): Promise<void> {
    this.emit({ type: 'pet.state', state: 'thinking', message: text })
    window.setTimeout(() => {
      this.emit({ type: 'task.completed', title: text })
    }, 1200)
  }

  private emit(event: PetEvent): void {
    this.handler?.(event)
  }
}

