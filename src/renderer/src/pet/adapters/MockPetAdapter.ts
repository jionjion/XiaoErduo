import type { PetAdapter, PetEvent } from './PetAdapter'

export class MockPetAdapter implements PetAdapter {
  private handler: ((event: PetEvent) => void) | null = null

  async connect(): Promise<void> {
    this.emit({ type: 'message', text: 'I am ready.' })
    this.emit({ type: 'pet.action', action: 'wave', message: 'Hi!' })
  }

  disconnect(): void {}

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
