import type { PetAction, PetState } from '../core/petState'

export interface PetRenderer {
  load(): Promise<void>
  setState(state: PetState): void
  playAction(action: PetAction): void
  destroy(): void
}

