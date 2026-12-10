import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import * as api from '@/api/client'

/** The signed-in user. `load()` asks the API once per page load; the router guard waits for it. */
export const useAuthStore = defineStore('auth', () => {
  const user = ref<api.Me | null>(null)
  const loaded = ref(false)
  let pending: Promise<void> | null = null

  const isSignedIn = computed(() => user.value !== null)
  const canInvite = computed(
    () =>
      !!user.value && (user.value.isAdmin || user.value.leagues.some((l) => l.role === 'Manager')),
  )

  function load(): Promise<void> {
    if (loaded.value) return Promise.resolve()
    pending ??= api
      .getMe()
      .then((me) => {
        user.value = me
      })
      .catch(() => {
        // 401 = not signed in. Any other error (API down) is shown on the page that needs it.
        user.value = null
      })
      .finally(() => {
        loaded.value = true
        pending = null
      })
    return pending
  }

  async function login(email: string, password: string, rememberMe: boolean) {
    user.value = await api.login(email, password, rememberMe)
  }

  async function register(request: api.RegisterRequest) {
    user.value = await api.register(request)
  }

  /** Reloads the signed-in user, e.g. after joining a league (the header and canInvite depend on it). */
  async function reload() {
    try {
      user.value = await api.getMe()
    } catch {
      // keep what we had
    }
  }

  async function logout() {
    try {
      await api.logout()
    } finally {
      user.value = null
    }
  }

  return { user, loaded, isSignedIn, canInvite, load, login, register, reload, logout }
})
