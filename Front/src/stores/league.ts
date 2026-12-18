import { ref, watch } from 'vue'
import { defineStore } from 'pinia'
import { getMyLeagues, type MyLeagues } from '@/api/client'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'

/**
 * The league you're looking at, and the list of your leagues, shared across the site.
 *
 * selectedId: opening any league page (Players, Matches, a Player page) or picking a league on the Invites or Manage
 * page selects it; the header's Players, Matches and Rules links, the league switchers and the Invites and Manage
 * pages start from it. Saved in localStorage per player, so it survives a reload and two people on one browser don't
 * share it. It's only a starting point: defaultLeague() checks the league is one you can pick there.
 *
 * mine: your leagues (GET /api/me/leagues), loaded once and kept for the league switchers. My leagues reloads it
 * every visit (its cards show live stats). Another player signing in drops it; joining a league or answering an
 * invite marks it out of date, so the next page reloads it (the old list stays on screen meanwhile).
 */
export const useLeagueStore = defineStore('league', () => {
  const auth = useAuthStore()
  const notifications = useNotificationsStore()
  const selectedId = ref<number | null>(null)
  const mine = ref<MyLeagues | null>(null)
  let pending: Promise<MyLeagues> | null = null
  let outOfDate = false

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

  // Another player signed in (or out): their saved choice, and none of the last player's leagues.
  watch(
    () => auth.user?.playerId ?? null,
    () => {
      selectedId.value = read()
      mine.value = null
    },
    { immediate: true },
  )
  // The user reloaded (e.g. after joining a league) or an invite was answered: the list may have changed.
  watch([() => auth.user, () => notifications.invitesChanged], () => {
    outOfDate = true
  })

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

  /** Your leagues: the kept list, or a fresh one when `fresh` (or nothing is kept yet). */
  function loadMine(fresh = false): Promise<MyLeagues> {
    if (mine.value && !fresh && !outOfDate) return Promise.resolve(mine.value)
    pending ??= getMyLeagues()
      .then((m) => {
        outOfDate = false
        return (mine.value = m)
      })
      .finally(() => (pending = null))
    return pending
  }

  /** The selected league if it's one of `allowed`, else null. */
  function pick(allowed: number[]): number | null {
    return selectedId.value !== null && allowed.includes(selectedId.value) ? selectedId.value : null
  }

  const newestFirst = <T extends { startDate: string | null }>(list: T[]) =>
    [...list].sort((a, b) => (b.startDate ?? '').localeCompare(a.startDate ?? ''))

  /**
   * The league a page opens when its address doesn't say: the selected league if it's in `allowed` (unless
   * `useSelected` is false), else the most recently started running league you play in, then one you manage, then
   * one about to start, then a finished one. `allowed` left out: any of your leagues. Null when none is allowed.
   */
  function defaultLeague(allowed?: number[], useSelected = true): number | null {
    const m = mine.value
    const yours = m ? [...m.active, ...m.archived, ...m.managed].map((l) => l.leagueId) : []
    const ok = (id: number) => (allowed ?? yours).includes(id)
    if (useSelected && selectedId.value !== null && ok(selectedId.value)) return selectedId.value
    const order = m
      ? [
          ...newestFirst(m.active.filter((l) => l.status === 'Active')),
          ...newestFirst(m.managed.filter((l) => l.status === 'Active')),
          ...newestFirst(m.active),
          ...newestFirst(m.managed.filter((l) => l.status !== 'Finished')),
          ...m.archived,
          ...m.managed,
        ]
      : []
    return order.map((l) => l.leagueId).find(ok) ?? allowed?.[0] ?? null
  }

  return { selectedId, mine, select, loadMine, pick, defaultLeague }
})
