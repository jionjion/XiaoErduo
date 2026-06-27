import type { PetAPI } from '../../../shared/petApi'

declare global {
  interface Window {
    petAPI: PetAPI
  }
}
