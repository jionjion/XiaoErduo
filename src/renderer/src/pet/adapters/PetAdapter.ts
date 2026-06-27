import type { PetAction, PetState } from '../core/petState'

export type PetEvent =
  | { type: 'pet.state'; state: PetState; message?: string }
  | { type: 'pet.action'; action: PetAction; message?: string }
  | { type: 'message'; text: string }
  | { type: 'task.started'; title?: string }
  | { type: 'task.completed'; title?: string }
  | { type: 'task.failed'; reason?: string }

export interface PetAdapter {
  connect(): Promise<void>
  disconnect(): void
  onEvent(handler: (event: PetEvent) => void): void
  sendMessage(text: string): Promise<void>
}

