export type PetState = 'idle' | 'happy' | 'sleepy' | 'thinking' | 'working' | 'error'

export type PetAction = 'tap' | 'jump' | 'wagTail' | 'sleep'

export const PET_STATE_MESSAGES: Record<PetState, string> = {
  idle: 'Ready',
  happy: 'Happy',
  sleepy: 'Sleepy',
  thinking: 'Thinking',
  working: 'Working',
  error: 'Needs help'
}

