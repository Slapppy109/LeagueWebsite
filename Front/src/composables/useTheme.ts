import { computed, ref, watch } from 'vue'

/**
 * Light / dark theme.
 * - 'system' follows the operating system setting (and updates live when it changes).
 * - The choice is saved in localStorage, so it's remembered per browser.
 * - The resolved theme is written to <html data-theme="light|dark">; palette.css does the rest.
 * index.html runs the same logic before the app loads, so there's no flash of the wrong theme.
 */
export type ThemeMode = 'system' | 'light' | 'dark'

const STORAGE_KEY = 'league.theme'
const darkQuery = window.matchMedia('(prefers-color-scheme: dark)')

function readSaved(): ThemeMode {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    return saved === 'light' || saved === 'dark' ? saved : 'system'
  } catch {
    return 'system'
  }
}

// Module-level state: one theme for the whole app.
const mode = ref<ThemeMode>(readSaved())
const systemPrefersDark = ref(darkQuery.matches)
darkQuery.addEventListener('change', (e) => {
  systemPrefersDark.value = e.matches
})

const resolved = computed<'light' | 'dark'>(() =>
  mode.value === 'system' ? (systemPrefersDark.value ? 'dark' : 'light') : mode.value,
)

watch(
  resolved,
  (theme) => {
    document.documentElement.dataset.theme = theme
  },
  { immediate: true },
)

watch(mode, (value) => {
  try {
    if (value === 'system') localStorage.removeItem(STORAGE_KEY)
    else localStorage.setItem(STORAGE_KEY, value)
  } catch {
    // Storage blocked (e.g. some private modes): the choice just won't be remembered.
  }
})

const order: ThemeMode[] = ['system', 'light', 'dark']

export function useTheme() {
  /** Cycles Auto → Light → Dark → Auto. */
  function cycle() {
    mode.value = order[(order.indexOf(mode.value) + 1) % order.length]!
  }
  return { mode, resolved, cycle }
}
