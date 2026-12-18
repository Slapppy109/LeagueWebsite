import { computed, ref, watch } from 'vue'
import { defineStore } from 'pinia'

/**
 * Light / dark theme, for the whole app.
 * - 'system' follows the operating system setting (and updates live when it changes).
 * - The choice is saved in localStorage, so it's remembered per browser.
 * - The resolved theme is written to <html data-theme="light|dark">; palette.css does the rest.
 * index.html runs the same logic before the app loads, so there's no flash of the wrong theme.
 */
export type ThemeMode = 'system' | 'light' | 'dark'

const STORAGE_KEY = 'league.theme'
const ORDER: ThemeMode[] = ['system', 'light', 'dark']

function readSaved(): ThemeMode {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    return saved === 'light' || saved === 'dark' ? saved : 'system'
  } catch {
    return 'system'
  }
}

export const useThemeStore = defineStore('theme', () => {
  const mode = ref<ThemeMode>(readSaved())
  const darkQuery = window.matchMedia('(prefers-color-scheme: dark)')
  const systemPrefersDark = ref(darkQuery.matches)
  darkQuery.addEventListener('change', (e) => {
    systemPrefersDark.value = e.matches
  })

  const resolved = computed<'light' | 'dark'>(() =>
    mode.value === 'system' ? (systemPrefersDark.value ? 'dark' : 'light') : mode.value,
  )

  // Apply the theme to the page now and whenever it changes (the choice or the system setting).
  watch(
    resolved,
    (theme) => {
      document.documentElement.dataset.theme = theme
    },
    { immediate: true },
  )

  // Remember the choice; Auto is the default, so it's stored as no choice.
  watch(mode, (value) => {
    try {
      if (value === 'system') localStorage.removeItem(STORAGE_KEY)
      else localStorage.setItem(STORAGE_KEY, value)
    } catch {
      // Storage blocked (e.g. some private modes): the choice just won't be remembered.
    }
  })

  /** Cycles Auto → Light → Dark → Auto. */
  function cycle() {
    mode.value = ORDER[(ORDER.indexOf(mode.value) + 1) % ORDER.length]!
  }

  return { mode, resolved, cycle }
})
