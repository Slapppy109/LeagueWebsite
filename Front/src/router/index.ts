import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import HomeView from '@/views/HomeView.vue'

declare module 'vue-router' {
  interface RouteMeta {
    /** Reachable without signing in. Everything else needs a signed-in user. */
    public?: boolean
    /** Signed-in users are sent to the home page instead. */
    guestOnly?: boolean
  }
}

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    {
      path: '/',
      name: 'home',
      component: HomeView,
    },
    {
      path: '/login',
      name: 'login',
      component: () => import('@/views/LoginView.vue'),
      meta: { public: true, guestOnly: true },
    },
    {
      path: '/register',
      name: 'register',
      component: () => import('@/views/RegisterView.vue'),
      meta: { public: true },
    },
    {
      // Header "Players" link: opens your most recently started active league.
      path: '/players',
      name: 'players-home',
      component: () => import('@/views/PlayersHomeView.vue'),
      meta: { section: 'players' },
    },
    {
      path: '/leagues/:leagueId(\\d+)/players',
      name: 'players',
      component: () => import('@/views/PlayersView.vue'),
      meta: { section: 'players' },
    },
    {
      path: '/leagues/:leagueId(\\d+)/players/:playerId(\\d+)',
      name: 'player',
      component: () => import('@/views/PlayerView.vue'),
      meta: { section: 'players' },
    },
    {
      path: '/invites',
      name: 'invites',
      // Players who open it see "Only league managers can send invites"; the API checks again.
      component: () => import('@/views/InvitesView.vue'),
    },
  ],
})

router.beforeEach(async (to) => {
  const auth = useAuthStore()
  await auth.load()

  if (to.meta.public) {
    return to.meta.guestOnly && auth.isSignedIn ? { name: 'home' } : true
  }
  if (!auth.isSignedIn) {
    return { name: 'login', query: to.fullPath === '/' ? {} : { redirect: to.fullPath } }
  }
  return true
})

export default router
