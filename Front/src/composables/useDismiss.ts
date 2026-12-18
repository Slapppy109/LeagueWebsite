import { onBeforeUnmount, onMounted, watch, type Ref } from 'vue'
import { useRoute } from 'vue-router'

/**
 * Closes a drop-down panel (the bell, the League selector) on a click outside `root`, on Escape anywhere, and when
 * the page changes (a link in the panel was followed). `close(true)` means put focus back on the panel's button.
 *
 * composedPath, not contains(target): a button that swaps itself out (Dispute, Decline, Cancel) is gone from the
 * panel by the time the click reaches the document, which would read as a click outside.
 */
export function useDismiss(
  root: Ref<HTMLElement | null>,
  isOpen: () => boolean,
  close: (returnFocus: boolean) => void,
) {
  const route = useRoute()
  const onClick = (event: MouseEvent) => {
    if (isOpen() && root.value && !event.composedPath().includes(root.value)) close(false)
  }
  const onKey = (event: KeyboardEvent) => {
    if (event.key === 'Escape' && isOpen()) close(true)
  }
  onMounted(() => {
    document.addEventListener('click', onClick)
    document.addEventListener('keydown', onKey)
  })
  onBeforeUnmount(() => {
    document.removeEventListener('click', onClick)
    document.removeEventListener('keydown', onKey)
  })
  // Following a link from the panel lands on a new page: the panel shouldn't stay open over it.
  watch(
    () => route.fullPath,
    () => close(false),
  )
}
