import { ref, watch } from 'vue'
import { defineStore } from 'pinia'
import { useAuthStore } from '@/stores/auth'

/**
 * The league you're looking at, shared across the site. Opening any league page (Players, Matches, a Player page)
 * or picking a league on the Invites page selects it; the header's Players and Matches links, the league switchers
 * and the Invites page start from it. Saved in localStorage per player, so it survives a reload and two people on
 * one browser don't share it.
 *
 * It's only a starting point: each place that reads it checks the league is one you can pick there, and falls back
 * to its own default otherwise (e.g. after you leave a league).
 */
export const useLeagueStore = defineStore('league', () => {
  const auth = useAuthStore()
  const selectedId = ref<number | null>(null)

  const key = () => (auth.user ? `league.selected.${auth.user.playerId}` : null)

  function read(): number | null {
    const k = key()
    if (!k) return null
    try {
      const id = Number(localStorage.getItem(k))
      return Number.isInteger(id) && id > 0 ? id : null
    } catch {
      return null // storage blocked (private mode, settings)
    }
  }

  // Load the saved choice whenever the signed-in player changes (sign in, sign out, another account).
  watch(
    () => auth.user?.playerId ?? null,
    () => {
      selectedId.value = read()
    },
    { immediate: true },
  )

  function select(id: number) {
    if (!Number.isInteger(id) || id <= 0 || selectedId.value === id) return
    selectedId.value = id
    const k = key()
    if (!k) return
    try {
      localStorage.setItem(k, String(id))
    } catch {
      // not saved; still remembered until the page reloads
    }
  }

  /** The selected league if it's one of `allowed`, else null. */
  function pick(allowed: number[]): number | null {
    return selectedId.value !== null && allowed.includes(selectedId.value) ? selectedId.value : null
  }

  return { selectedId, select, pick }
})
