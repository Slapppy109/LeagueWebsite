import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'
import HomeView from '@/views/HomeView.vue'

declare module 'vue-router' {
  interface RouteMeta {
    /** Reachable without signing in. Everything else needs a signed-in user. */
    public?: boolean
    /** Signed-in users are sent to the home page instead. */
    guestOnly?: boolean
    /** Site admins only; everyone else is sent to the home page. */
    adminOnly?: boolean
    /** Which header section the page belongs to; 'home' is the landing page that opens your player page. */
    section?: 'players' | 'matches' | 'rules' | 'home'
  }
}

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  // A new page starts at the top; Back/Forward return to where you were; changing only the query or hash (tabs,
  // filters, #result) leaves the scroll alone, and the page handles it.
  scrollBehavior(to, from, savedPosition) {
    if (savedPosition) return savedPosition
    if (to.path === from.path) return false
    return { top: 0 }
  },
  routes: [
    {
      // Signed in: your own player page in your latest league (see PlayersHomeView). Signed out: the guard below
      // sends you to sign in, which brings you back here.
      path: '/',
      name: 'home',
      component: () => import('@/views/PlayersHomeView.vue'),
      meta: { section: 'home' },
    },
    {
      path: '/leagues',
      name: 'leagues',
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
      // Header "Matches" link: same choice of league as "Players".
      path: '/matches',
      name: 'matches-home',
      component: () => import('@/views/PlayersHomeView.vue'),
      meta: { section: 'matches' },
    },
    {
      path: '/leagues/:leagueId(\\d+)/matches',
      name: 'matches',
      component: () => import('@/views/MatchesView.vue'),
      meta: { section: 'matches' },
    },
    {
      // Site admins: create and delete leagues, manage accounts (roles, password reset links, delete).
      path: '/admin',
      name: 'admin',
      component: () => import('@/views/AdminView.vue'),
      meta: { adminOnly: true },
    },
    {
      // Where a password reset link from the Admin page lands (works signed out).
      path: '/reset-password',
      name: 'reset-password',
      component: () => import('@/views/ResetPasswordView.vue'),
      meta: { public: true },
    },
    {
      path: '/invites',
      name: 'invites',
      // Players who open it see "Only league managers can send invites"; the API checks again.
      component: () => import('@/views/InvitesView.vue'),
    },
    {
      // League managers and site admins: paint points, pairings, league points and rules (?league= picks the league).
      // Players who open it see "Only league managers can manage a league"; the API checks again.
      path: '/manage',
      name: 'manage',
      component: () => import('@/views/ManageView.vue'),
    },
    {
      // Header "Rules" link: same choice of league as "Players".
      path: '/rules',
      name: 'rules-home',
      component: () => import('@/views/PlayersHomeView.vue'),
      meta: { section: 'rules' },
    },
    {
      // A league's current rules, as its manager published them on the Manage page.
      path: '/leagues/:leagueId(\\d+)/rules',
      name: 'rules',
      component: () => import('@/views/RulesView.vue'),
      meta: { section: 'rules' },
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
  if (to.meta.adminOnly && !auth.user?.isAdmin) return { name: 'home' }
  return true
})

// Any page under /leagues/:leagueId selects that league for the rest of the site (see stores/league.ts).
router.afterEach((to) => {
  const id = Number(to.params.leagueId)
  if (id && useAuthStore().isSignedIn) useLeagueStore().select(id)
})

export default router
