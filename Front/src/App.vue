<script setup lang="ts">
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useThemeStore } from '@/stores/theme'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'
import { useNotificationsStore } from '@/stores/notifications'
import NotificationBell from '@/components/NotificationBell.vue'

const auth = useAuthStore()
const theme = useThemeStore()

const themeLabel = computed(() => ({ system: 'Auto', light: 'Light', dark: 'Dark' })[theme.mode])
const route = useRoute()
/** The Players list lights up the header's "Players" link; a single player's page doesn't. */
const inPlayers = computed(() => route.meta.section === 'players' && route.name !== 'player')
const inMatches = computed(() => route.meta.section === 'matches')
const inRules = computed(() => route.meta.section === 'rules')
// Players / Matches / Rules open the selected league when you're in it (site admins: any league, since they manage them
// all); otherwise /players and /matches pick one for you.
const leagueStore = useLeagueStore()
const selectedLeague = computed(() =>
  auth.user?.isAdmin
    ? leagueStore.selectedId
    : leagueStore.pick(auth.user?.leagues.map((l) => l.leagueId) ?? []),
)
const playersLink = computed(() =>
  selectedLeague.value ? `/leagues/${selectedLeague.value}/players` : '/players',
)
const matchesLink = computed(() =>
  selectedLeague.value ? `/leagues/${selectedLeague.value}/matches` : '/matches',
)
const rulesLink = computed(() =>
  selectedLeague.value ? `/leagues/${selectedLeague.value}/rules` : '/rules',
)
// On an invite link, "Sign in" opens the sign-in-and-join form for that invite instead of the plain sign-in page.
const signInLink = computed(() =>
  route.name === 'register' && typeof route.query.code === 'string'
    ? { name: 'register', query: { code: route.query.code, mode: 'signin' } }
    : { name: 'login' },
)

const notifications = useNotificationsStore()
// Notifications are checked while someone is signed in (every minute, see stores/notifications.ts).
watch(
  () => auth.isSignedIn,
  (signedIn) => (signedIn ? notifications.start() : notifications.stop()),
  { immediate: true },
)
const router = useRouter()

// Phone menu (below 720px the nav and user menu move into a drop-down panel).
const menuOpen = ref(false)

// The header's height, as --header-height, so things that stick while you scroll (the player tabs) sit just under
// it on phones, where the header sticks too.
const headerEl = ref<HTMLElement | null>(null)
let headerObserver: ResizeObserver | null = null
onMounted(() => {
  if (!headerEl.value || typeof ResizeObserver === 'undefined') return
  headerObserver = new ResizeObserver(([entry]) => {
    const height = entry?.target.getBoundingClientRect().height ?? 0
    document.documentElement.style.setProperty('--header-height', `${Math.round(height)}px`)
  })
  headerObserver.observe(headerEl.value)
})
onBeforeUnmount(() => headerObserver?.disconnect())
// A link in the phone menu was followed: close the menu on the new page.
watch(
  () => route.fullPath,
  () => {
    menuOpen.value = false
  },
)

async function signOut() {
  menuOpen.value = false
  await auth.logout()
  await router.push({ name: 'login', query: { signedOut: '1' } })
}
</script>

<template>
  <header ref="headerEl" class="site-header" @keydown.esc="menuOpen = false">
    <RouterLink to="/" class="brand">Warhammer League</RouterLink>

    <nav v-if="auth.user" class="site-nav desktop-only" aria-label="Main">
      <RouterLink to="/leagues">My leagues</RouterLink>
      <RouterLink
        :to="rulesLink"
        :class="{ current: inRules }"
        :aria-current="inRules ? 'page' : undefined"
      >
        Rules
      </RouterLink>
      <RouterLink
        :to="playersLink"
        :class="{ current: inPlayers }"
        :aria-current="inPlayers ? 'page' : undefined"
      >
        Players
      </RouterLink>
      <RouterLink
        :to="matchesLink"
        :class="{ current: inMatches }"
        :aria-current="inMatches ? 'page' : undefined"
      >
        Matches
      </RouterLink>
      <RouterLink v-if="auth.canInvite" to="/invites">Invites</RouterLink>
      <RouterLink v-if="auth.canInvite" to="/manage">Manage</RouterLink>
      <RouterLink v-if="auth.user.isAdmin" to="/admin">Admin</RouterLink>
    </nav>

    <div class="header-right">
      <button
        type="button"
        class="theme-toggle"
        :class="{ 'in-menu-on-phone': auth.user }"
        :title="`Theme: ${themeLabel} (click to change)`"
        :aria-label="`Theme: ${themeLabel}. Click to change.`"
        @click="theme.cycle"
      >
        <!-- Auto: half-filled circle -->
        <svg v-if="theme.mode === 'system'" viewBox="0 0 16 16" aria-hidden="true">
          <circle cx="8" cy="8" r="6" fill="none" stroke="currentColor" stroke-width="1.5" />
          <path d="M8 2a6 6 0 0 1 0 12z" fill="currentColor" />
        </svg>
        <!-- Light: sun -->
        <svg v-else-if="theme.mode === 'light'" viewBox="0 0 16 16" aria-hidden="true">
          <circle cx="8" cy="8" r="3" fill="currentColor" />
          <path
            d="M8 1v2M8 13v2M1 8h2M13 8h2M3 3l1.4 1.4M11.6 11.6 13 13M3 13l1.4-1.4M11.6 4.4 13 3"
            stroke="currentColor"
            stroke-width="1.5"
            stroke-linecap="round"
          />
        </svg>
        <!-- Dark: moon -->
        <svg v-else viewBox="0 0 16 16" aria-hidden="true">
          <path d="M13.5 10.2A6 6 0 0 1 5.8 2.5a6 6 0 1 0 7.7 7.7z" fill="currentColor" />
        </svg>
        <span class="theme-label">{{ themeLabel }}</span>
      </button>

      <NotificationBell v-if="auth.user" />

      <!-- Signed out (e.g. on an invite link): a way in for people who already have an account -->
      <template v-if="!auth.user && route.name !== 'login'">
        <span class="signin-hint desktop-only"
          >Already have an account? <RouterLink :to="signInLink">Sign in</RouterLink></span
        >
        <RouterLink :to="signInLink" class="signin-link mobile-only">Sign in</RouterLink>
      </template>

      <div v-if="auth.user" class="user-menu desktop-only">
        <span>{{ auth.user.displayName }}</span>
        <span v-if="auth.user.isAdmin" class="badge">Admin</span>
        <button type="button" class="link-button" @click="signOut">Sign out</button>
      </div>

      <button
        v-if="auth.user"
        type="button"
        class="menu-button mobile-only"
        :aria-expanded="menuOpen"
        aria-controls="mobile-menu"
        :aria-label="menuOpen ? 'Close menu' : 'Open menu'"
        @click="menuOpen = !menuOpen"
      >
        <svg viewBox="0 0 20 20" aria-hidden="true">
          <path
            v-if="!menuOpen"
            d="M3 5h14M3 10h14M3 15h14"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
          />
          <path
            v-else
            d="M5 5l10 10M15 5L5 15"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
          />
        </svg>
      </button>
    </div>

    <!-- Phone menu -->
    <div v-if="auth.user && menuOpen" id="mobile-menu" class="mobile-menu mobile-only">
      <nav class="mobile-nav" aria-label="Main">
        <RouterLink to="/leagues">My leagues</RouterLink>
        <RouterLink
          :to="rulesLink"
          :class="{ current: inRules }"
          :aria-current="inRules ? 'page' : undefined"
        >
          Rules
        </RouterLink>
        <RouterLink
          :to="playersLink"
          :class="{ current: inPlayers }"
          :aria-current="inPlayers ? 'page' : undefined"
        >
          Players
        </RouterLink>
        <RouterLink
          :to="matchesLink"
          :class="{ current: inMatches }"
          :aria-current="inMatches ? 'page' : undefined"
        >
          Matches
        </RouterLink>
        <RouterLink v-if="auth.canInvite" to="/invites">Invites</RouterLink>
        <RouterLink v-if="auth.canInvite" to="/manage">Manage</RouterLink>
        <RouterLink v-if="auth.user.isAdmin" to="/admin">Admin</RouterLink>
      </nav>
      <div class="mobile-user">
        <span>
          Signed in as <strong>{{ auth.user.displayName }}</strong>
          <span v-if="auth.user.isAdmin" class="badge">Admin</span>
        </span>
        <button type="button" class="link-button" @click="signOut">Sign out</button>
      </div>
      <!-- On phones the theme switch lives here instead of taking a spot in the header. -->
      <button type="button" class="menu-theme" @click="theme.cycle">
        Theme: <strong>{{ themeLabel }}</strong>
        <span class="muted-light">(tap to change)</span>
      </button>
    </div>
  </header>

  <main class="site-main">
    <RouterView />
  </main>
</template>

<style>
html {
  -webkit-text-size-adjust: 100%; /* stop iOS enlarging text in landscape */
}

/* Our own hover/focus styles replace the grey box mobile browsers flash on tap. */
a,
button {
  -webkit-tap-highlight-color: transparent;
}

body {
  margin: 0;
  font-family: var(--font-body);
  line-height: 1.5;
  color: var(--text);
  background: var(--bg);
}

a {
  color: var(--link);
}

a:hover {
  color: var(--link-hover);
}

:focus-visible {
  outline: 2px solid var(--focus-ring);
  outline-offset: 2px;
}

/* ---- Shared form styles ---- */
.form-card {
  max-width: 420px;
  margin: 2rem auto;
  padding: 1.5rem 1.75rem;
  background: var(--surface);
  border: 1px solid var(--border);
  border-top: 4px solid var(--primary-accent);
  border-radius: 8px;
}

@media (max-width: 720px) {
  .form-card {
    margin: 0.5rem auto 1.5rem;
    padding: 1.25rem;
  }
}

.form-card h1 {
  margin-top: 0;
  font-size: 1.8rem;
}

.field {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  margin-bottom: 1rem;
}

.field label {
  font-weight: 600;
  font-size: 0.9rem;
}

.field input,
.field select {
  padding: 0.5rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  font: inherit;
}

.field input:focus,
.field select:focus {
  border-color: var(--primary-accent);
}

.field-hint {
  color: var(--text-muted);
  font-size: 0.85rem;
}

.field-error {
  color: var(--error-text);
  font-size: 0.85rem;
}

.checkbox {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin-bottom: 1rem;
}

.checkbox input {
  accent-color: var(--primary);
}

.error-banner {
  background: var(--error-bg);
  color: var(--error-text);
  border-left: 4px solid var(--error-border);
  border-radius: 6px;
  padding: 0.6rem 0.8rem;
  margin-bottom: 1rem;
}

.primary-button {
  background: var(--primary);
  color: var(--text-on-dark);
  border: none;
  border-radius: 6px;
  padding: 0.6rem 1.1rem;
  font: inherit;
  font-weight: 600;
  cursor: pointer;
}

.primary-button:hover:not(:disabled) {
  background: var(--primary-hover);
}

.primary-button:disabled {
  opacity: 0.6;
  cursor: default;
}

.link-button {
  background: none;
  border: none;
  padding: 0;
  color: var(--link);
  font: inherit;
  text-decoration: underline;
  cursor: pointer;
}

.link-button:hover {
  color: var(--link-hover);
}

.muted {
  color: var(--text-muted);
}
</style>

<style scoped>
.site-header {
  position: relative; /* the phone notification panel is placed under the header */
  /* Above the league selector (31–32), so the bell's panel, which sits inside the header, opens over it;
     below dialogs (50). */
  z-index: 35;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0 1.5rem;
  min-height: 2.25rem;
  padding: 0.75rem 1.5rem;
  background: var(--header-bg);
  color: var(--header-text);
  border-bottom: 3px solid var(--primary-accent);
}

.brand {
  color: var(--header-text);
  font-size: 1.3rem; /* display font (league.css), which runs narrow */
  font-weight: 700;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  text-decoration: none;
}

.brand:hover {
  color: var(--accent);
}

.site-nav {
  display: flex;
  gap: 1rem;
}

.site-nav a {
  color: var(--header-link);
  text-decoration: none;
}

.site-nav a:hover {
  color: var(--header-text);
}

.site-nav a.router-link-exact-active,
.site-nav a.current {
  color: var(--header-link-active);
  text-decoration: underline;
  text-underline-offset: 4px;
}

.header-right {
  margin-left: auto;
  display: flex;
  align-items: center;
  gap: 1.25rem;
}

.theme-toggle {
  background: transparent;
  color: var(--header-link);
  border: 1px solid var(--header-control-border);
  border-radius: 999px;
  padding: 0.15rem 0.7rem;
  font: inherit;
  font-size: 0.8rem;
  cursor: pointer;
}

.theme-toggle svg {
  width: 0.9rem;
  height: 0.9rem;
  vertical-align: -0.15rem;
  margin-right: 0.25rem;
}

.theme-toggle:hover {
  color: var(--header-text);
  border-color: var(--accent);
}

.signin-hint {
  font-size: 0.875rem;
  color: var(--header-link);
}

.signin-hint a,
.signin-link {
  color: var(--header-text);
  font-weight: 600;
}

.signin-link {
  font-size: 0.875rem;
  padding: 0.5rem 0;
}

.user-menu {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  font-size: 0.9rem;
}

.user-menu .link-button {
  color: var(--header-link);
}

.user-menu .link-button:hover {
  color: var(--header-text);
}

.badge {
  background: var(--accent);
  color: var(--text);
  border-radius: 999px;
  padding: 0 0.5rem;
  font-size: 0.75rem;
  font-weight: 700;
}

.site-main {
  max-width: 1100px;
  margin: 0 auto;
  padding: 1.5rem;
}

/* ---- Phone menu ---- */
.menu-button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 2.75rem; /* 44px touch target */
  height: 2.75rem;
  margin: -0.5rem -0.75rem -0.5rem 0;
  background: transparent;
  color: var(--header-text);
  border: none;
  cursor: pointer;
}

.menu-button svg {
  width: 1.4rem;
  height: 1.4rem;
}

.mobile-menu {
  flex-basis: 100%;
  margin-top: 0.75rem;
  padding-top: 0.5rem;
  border-top: 1px solid var(--header-divider);
}

.mobile-nav {
  display: flex;
  flex-direction: column;
}

.mobile-nav a {
  padding: 0.7rem 0; /* tall enough to tap */
  color: var(--header-link);
  text-decoration: none;
  font-size: 1.05rem;
}

.mobile-nav a.router-link-exact-active,
.mobile-nav a.current {
  color: var(--header-link-active);
}

.mobile-user {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem 1rem;
  padding: 0.75rem 0 0.25rem;
  border-top: 1px solid var(--header-divider);
  color: var(--header-link);
  font-size: 0.95rem;
}

.mobile-user .badge {
  margin-left: 0.4rem;
}

.mobile-user .link-button {
  color: var(--header-text);
  padding: 0.5rem 0;
}

.menu-theme {
  display: block;
  width: 100%;
  min-height: 2.75rem;
  margin-top: 0.25rem;
  padding: 0.5rem 0;
  border: none;
  border-top: 1px solid var(--header-divider);
  background: none;
  color: var(--header-link);
  font: inherit;
  font-size: 0.95rem;
  text-align: left;
  cursor: pointer;
}

.menu-theme strong {
  color: var(--header-text);
}

.muted-light {
  color: var(--header-text-muted);
  font-size: 0.85rem;
}

.mobile-only {
  display: none;
}

@media (max-width: 720px) {
  /* Phones: the header stays at the top while you scroll, so the menu and bell are always in reach. */
  .site-header {
    position: sticky;
    top: 0;
    padding: 0.75rem 1rem;
  }

  .theme-toggle.in-menu-on-phone {
    display: none;
  }

  .desktop-only {
    display: none;
  }

  .mobile-only {
    display: inline-flex;
  }

  .mobile-menu.mobile-only {
    display: block;
  }

  .header-right {
    gap: 0.5rem;
  }

  /* Icon-only theme switch; the label stays for screen readers via aria-label. */
  .theme-label {
    display: none;
  }

  .theme-toggle {
    padding: 0.35rem 0.55rem;
  }

  .theme-toggle svg {
    margin-right: 0;
  }

  .site-main {
    padding: 1rem;
  }
}
</style>
