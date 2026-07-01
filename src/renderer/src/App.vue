<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { MockPetAdapter } from './pet/adapters/MockPetAdapter'
import { PetController } from './pet/core/petController'
import type { PetState } from './pet/core/petState'
import { StaticDogRenderer } from './pet/renderers/StaticDogRenderer'

const SINGLE_CLICK_DELAY_MS = 300
const IDLE_SLEEP_DELAY_MS = 30_000
const BUBBLE_VISIBLE_MS = 2400

const stageRef = ref<HTMLElement | null>(null)
const quickText = ref('')
const inputOpen = ref(false)
const petState = ref<PetState>('idle')
const petMessage = ref('')
const bubbleVisible = ref(false)
const bubbleKey = ref(0)
const showBubble = computed(() => bubbleVisible.value && petMessage.value.length > 0 && petState.value !== 'sleepy')
const showZzz = computed(() => petState.value === 'sleepy')

let controller: PetController | null = null
let unsubscribeController: (() => void) | null = null
let pointerStart: { x: number; y: number } | null = null
let dragging = false
let activeState: PetState = 'idle'
let singleClickTimer: number | null = null
let idleSleepTimer: number | null = null
let bubbleTimer: number | null = null

onMounted(async () => {
  if (!stageRef.value) return

  controller = new PetController(
    new StaticDogRenderer(stageRef.value),
    new MockPetAdapter()
  )
  unsubscribeController = controller.subscribe((snapshot) => {
    activeState = snapshot.state
    petState.value = snapshot.state
    showPetMessage(snapshot.message)
  })

  await controller.start()
  resetIdleSleepTimer()
})

onBeforeUnmount(() => {
  clearSingleClickTimer()
  clearIdleSleepTimer()
  clearBubbleTimer()
  unsubscribeController?.()
  controller?.stop()
  window.petAPI.window.stopDrag()
})

function onPointerDown(event: PointerEvent): void {
  if (event.button !== 0) return
  markActivity()
  pointerStart = { x: event.clientX, y: event.clientY }
  dragging = false
}

function onPointerMove(event: PointerEvent): void {
  markActivity(false)
  if (!pointerStart || dragging) return

  const dx = event.clientX - pointerStart.x
  const dy = event.clientY - pointerStart.y
  if (Math.hypot(dx, dy) < 6) return

  dragging = true
  controller?.playAction('playBow', 'Moving')
  window.petAPI.window.startDrag()
}

function onPointerUp(): void {
  markActivity()

  if (dragging) {
    window.petAPI.window.stopDrag()
  } else {
    scheduleSingleClickAction()
  }

  dragging = false
  pointerStart = null
}

function onPointerEnter(): void {
  markActivity()
  if (activeState === 'idle' || activeState === 'sleepy') {
    controller?.setState('happy', 'Hi!', true)
  }
}

function onPointerLeave(): void {
  if (activeState === 'happy') {
    controller?.setState('idle')
  }
}

function onDoubleClick(): void {
  clearSingleClickTimer()
  markActivity()
  controller?.setState('happy', 'Jump!', true)
  controller?.playAction('jump')
  toggleInput()
}

function toggleInput(): void {
  inputOpen.value = !inputOpen.value
  markActivity()
}

async function submitQuickText(): Promise<void> {
  const text = quickText.value.trim()
  if (!text || !controller) return

  markActivity()
  quickText.value = ''
  inputOpen.value = false
  await controller.sendMessage(text)
}

function scheduleSingleClickAction(): void {
  clearSingleClickTimer()
  singleClickTimer = window.setTimeout(() => {
    controller?.setState('happy', 'Pat pat', true)
    controller?.playAction('tap')
    singleClickTimer = null
  }, SINGLE_CLICK_DELAY_MS)
}

function markActivity(wakeFromSleep = true): void {
  if (wakeFromSleep && activeState === 'sleepy') {
    controller?.setState('idle')
  }
  resetIdleSleepTimer()
}

function resetIdleSleepTimer(): void {
  clearIdleSleepTimer()
  idleSleepTimer = window.setTimeout(() => {
    if (!controller || inputOpen.value) {
      resetIdleSleepTimer()
      return
    }

    if (activeState === 'idle' || activeState === 'happy') {
      controller.setState('sleepy', 'Zzz...')
      controller.playAction('sleep')
    }
  }, IDLE_SLEEP_DELAY_MS)
}

function clearSingleClickTimer(): void {
  if (singleClickTimer !== null) {
    window.clearTimeout(singleClickTimer)
    singleClickTimer = null
  }
}

function clearIdleSleepTimer(): void {
  if (idleSleepTimer !== null) {
    window.clearTimeout(idleSleepTimer)
    idleSleepTimer = null
  }
}

function showPetMessage(message: string): void {
  if (petState.value === 'idle' && message === 'Ready') {
    petMessage.value = ''
    bubbleVisible.value = false
    clearBubbleTimer()
    return
  }

  petMessage.value = message
  bubbleVisible.value = true
  bubbleKey.value += 1
  clearBubbleTimer()

  bubbleTimer = window.setTimeout(() => {
    bubbleVisible.value = false
    bubbleTimer = null
  }, BUBBLE_VISIBLE_MS)
}

function clearBubbleTimer(): void {
  if (bubbleTimer !== null) {
    window.clearTimeout(bubbleTimer)
    bubbleTimer = null
  }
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
      @pointerenter="onPointerEnter"
      @pointerleave="onPointerLeave"
      @dblclick.stop="onDoubleClick"
    />

    <div v-if="showBubble" :key="bubbleKey" class="pet-bubble">
      {{ petMessage }}
    </div>

    <div v-if="showZzz" class="pet-zzz" aria-hidden="true">
      <span>Z</span>
      <span>Z</span>
      <span>Z</span>
    </div>

    <form v-if="inputOpen" class="quick-input" @submit.prevent="submitQuickText">
      <input v-model="quickText" autofocus placeholder="Say something" />
      <button type="submit">Send</button>
    </form>
  </main>
</template>
