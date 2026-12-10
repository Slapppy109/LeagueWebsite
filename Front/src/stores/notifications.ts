import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/api/client'

const POLL_MS = 60_000

/**
 * The signed-in player's notifications (the bell in the header).
 * Action items clear when the match is confirmed or disputed; updates clear when marked as read.
 * `matchesChanged` goes up after a confirm or dispute so open pages can reload their match data.
 * `invitesChanged` goes up when a league invite is answered (bell or My leagues), so both stay in step.
 */
export const useNotificationsStore = defineStore('notifications', () => {
  const items = ref<api.NotificationItem[]>([])
  const loaded = ref(false)
  const error = ref('')
  const matchesChanged = ref(0)
  const invitesChanged = ref(0)
  let timer: ReturnType<typeof setInterval> | null = null

  const hasAny = computed(() => items.value.length > 0)
  const actionCount = computed(() => items.value.filter((n) => n.kind === 'Action').length)
  const unreadCount = computed(() => items.value.length - actionCount.value)

  async function refresh() {
    try {
      const list = await api.getNotifications()
      items.value = list.items
      error.value = ''
    } catch (e) {
      error.value = e instanceof api.ApiError ? e.message : 'Could not load notifications.'
    } finally {
      loaded.value = true
    }
  }

  /** Loads now and then every minute (only while the tab is visible). */
  function start() {
    if (timer) return
    void refresh()
    timer = setInterval(() => {
      if (document.visibilityState === 'visible') void refresh()
    }, POLL_MS)
  }

  function stop() {
    if (timer) clearInterval(timer)
    timer = null
    items.value = []
    loaded.value = false
  }

  function remove(id: number) {
    items.value = items.value.filter((n) => n.id !== id)
  }

  async function confirm(item: api.NotificationItem) {
    await api.confirmMatch(item.matchId!)
    remove(item.id)
    matchesChanged.value++
    void refresh()
  }

  async function dispute(item: api.NotificationItem, reason: string) {
    await api.disputeMatch(item.matchId!, reason.trim() || null)
    remove(item.id)
    matchesChanged.value++
    void refresh()
  }

  async function markRead(item: api.NotificationItem) {
    await api.markNotificationRead(item.id)
    remove(item.id)
  }

  /** Declines an action that allows it (the before-photo request): it leaves the list and isn't asked again. */
  async function ignore(item: api.NotificationItem) {
    await api.ignoreNotification(item.id)
    remove(item.id)
  }

  /** Join league from a league invite. Returns the league joined. */
  async function joinLeague(inviteId: number) {
    const joined = await api.acceptInvite(inviteId)
    items.value = items.value.filter((n) => n.inviteId !== inviteId)
    invitesChanged.value++
    void refresh()
    return joined
  }

  async function declineLeague(inviteId: number) {
    await api.declineInvite(inviteId)
    items.value = items.value.filter((n) => n.inviteId !== inviteId)
    invitesChanged.value++
    void refresh()
  }

  return {
    items,
    invitesChanged,
    joinLeague,
    declineLeague,
    loaded,
    error,
    matchesChanged,
    hasAny,
    actionCount,
    unreadCount,
    refresh,
    start,
    stop,
    confirm,
    dispute,
    markRead,
    ignore,
  }
})
