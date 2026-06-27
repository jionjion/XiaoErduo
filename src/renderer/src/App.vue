<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { MockPetAdapter } from './pet/adapters/MockPetAdapter'
import { PetController, type PetSnapshot } from './pet/core/petController'
import { StaticDogRenderer } from './pet/renderers/StaticDogRenderer'

const stageRef = ref<HTMLElement | null>(null)
const snapshot = ref<PetSnapshot>({ state: 'idle', message: 'Ready' })
const quickText = ref('')
const inputOpen = ref(false)

let controller: PetController | null = null
let unsubscribe: (() => void) | null = null
let pointerStart: { x: number; y: number } | null = null
let dragging = false

onMounted(async () => {
  if (!stageRef.value) return

  controller = new PetController(
    new StaticDogRenderer(stageRef.value),
    new MockPetAdapter()
  )

  unsubscribe = controller.subscribe((next) => {
    snapshot.value = next
  })

  await controller.start()
})

onBeforeUnmount(() => {
  unsubscribe?.()
  controller?.stop()
  window.petAPI.window.stopDrag()
})

function onPointerDown(event: PointerEvent): void {
  if (event.button !== 0) return
  pointerStart = { x: event.clientX, y: event.clientY }
  dragging = false
}

function onPointerMove(event: PointerEvent): void {
  if (!pointerStart || dragging) return

  const dx = event.clientX - pointerStart.x
  const dy = event.clientY - pointerStart.y
  if (Math.hypot(dx, dy) < 6) return

  dragging = true
  window.petAPI.window.startDrag()
}

function onPointerUp(): void {
  if (dragging) {
    window.petAPI.window.stopDrag()
  } else {
    controller?.playAction('tap', 'Woof!')
    controller?.setState('happy', 'Woof!', true)
  }

  dragging = false
  pointerStart = null
}

function toggleInput(): void {
  inputOpen.value = !inputOpen.value
}

async function submitQuickText(): Promise<void> {
  const text = quickText.value.trim()
  if (!text || !controller) return

  quickText.value = ''
  inputOpen.value = false
  await controller.sendMessage(text)
}
</script>

<template>
  <main class="pet-shell">
    <section
      ref="stageRef"
      class="pet-stage"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerUp"
      @dblclick.stop="toggleInput"
    />

    <div class="pet-bubble" :class="`state-${snapshot.state}`">
      {{ snapshot.message }}
    </div>

    <form v-if="inputOpen" class="quick-input" @submit.prevent="submitQuickText">
      <input v-model="quickText" autofocus placeholder="Say something" />
      <button type="submit">Send</button>
    </form>
  </main>
</template>

