<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, ref } from 'vue'

// A pop-up over the page (styles: .dialog-backdrop and .dialog in league.css). The parent shows it with v-if and
// closes it on `close`, which comes from Esc or a click on the backdrop; a parent that's busy saving can ignore it.
// Focus starts on the element marked data-autofocus (else the panel) and goes back, when the pop-up closes, to what
// had it when the pop-up opened. A parent that swaps the content without closing calls focusFirst() again.
// The panel itself takes focus without an outline (league.css .dialog:focus).
// alert: a warning that needs an answer (delete), read out as an alert dialog.
defineProps<{ labelledby: string; panelClass?: string; alert?: boolean }>()
const emit = defineEmits<{ close: [] }>()

const panel = ref<HTMLElement | null>(null)
const opener = document.activeElement as HTMLElement | null

async function focusFirst() {
  await nextTick()
  ;(panel.value?.querySelector<HTMLElement>('[data-autofocus]') ?? panel.value)?.focus()
}
onMounted(focusFirst)
// Only if focus is still in the pop-up (or lost): a page that moved it on purpose, e.g. to a new link, keeps it.
onBeforeUnmount(() => {
  const at = document.activeElement
  if (!at || at === document.body || panel.value?.contains(at)) opener?.focus()
})
defineExpose({ focusFirst })
</script>

<template>
  <div class="dialog-backdrop" @click.self="emit('close')" @keydown.esc="emit('close')">
    <div
      ref="panel"
      class="dialog"
      :class="panelClass"
      :role="alert ? 'alertdialog' : 'dialog'"
      aria-modal="true"
      :aria-labelledby="labelledby"
      tabindex="-1"
    >
      <slot />
    </div>
  </div>
</template>
