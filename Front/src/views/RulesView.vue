<script setup lang="ts">
import { computed, onWatcherCleanup, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { RouterLink, useRoute } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import PageSkeleton from '@/components/PageSkeleton.vue'
import RulesText from '@/components/RulesText.vue'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'
import { leagueSubLine, shortDate } from '@/utils/format'
import { headingAnchors, parseRules } from '@/utils/markdown'

// A league's rules as its manager last published them (Manage page, Rules tab). Read-only, for every member.
// The list of sections stays put while the rules scroll: a column on the left on desktop, a bar under the header on
// phones, each with Return to top.
const route = useRoute()
const auth = useAuthStore()
const leagueId = computed(() => Number(route.params.leagueId))

const league = ref<api.LeagueDetail | null>(null)
const rules = ref<api.RulesVersion | null>(null)
const players = ref<api.PlayerListItem[]>([])
const leagueStore = useLeagueStore()
const { mine } = storeToRefs(leagueStore)
const loading = ref(true)
const error = ref('')
// Phones: the section list folds into the bar.
const sectionsOpen = ref(false)

// Load the league's rules (and its players, for who to ask) whenever the league in the address changes.
watch(
  leagueId,
  async (id) => {
    // A newer league picked while this one loaded: its answer is dropped.
    let stale = false
    onWatcherCleanup(() => (stale = true))
    loading.value = true
    error.value = ''
    sectionsOpen.value = false
    try {
      const [lg, r, ps] = await Promise.all([
        api.getLeague(id),
        api.getRules(id),
        api.getPlayers(id),
        leagueStore.loadMine(),
      ])
      if (stale) return
      league.value = lg
      rules.value = r ?? null
      players.value = ps
    } catch (e) {
      if (stale) return
      error.value =
        e instanceof api.ApiError && e.status === 404
          ? 'League not found.'
          : 'Could not load the rules.'
    } finally {
      if (!stale) loading.value = false
    }
  },
  { immediate: true },
)

// The file's own title ("# Tuesday Night Crusade rules") repeats the page title, so a "# " heading on the first line
// is left out of the text and the section list.
const blocks = computed(() =>
  parseRules((rules.value?.markdown ?? '').replace(/^\s*#[ \t]+[^\n]*/, '')),
)
const anchors = computed(() => headingAnchors(blocks.value))
const sections = computed(() =>
  [...anchors.value].map(([i, id]) => ({
    id,
    text: blocks.value[i]!.text,
    sub: blocks.value[i]!.kind === 'subheading',
  })),
)
const topCount = computed(() => sections.value.filter((s) => !s.sub).length)

const finished = computed(() => league.value?.status === 'Finished')
// Who to ask: the league's managers who play in it ("Marcus Vale or Kat Lind").
const managers = computed(() => {
  const names = players.value.filter((p) => p.role === 'Manager').map((p) => p.displayName)
  return names.length > 1 ? `${names.slice(0, -1).join(', ')} or ${names.at(-1)}` : (names[0] ?? '')
})
const canManage = computed(
  () =>
    !!auth.user &&
    (auth.user.isAdmin ||
      auth.user.leagues.some((l) => l.leagueId === leagueId.value && l.role === 'Manager')),
)
const manageLink = computed(() => ({ name: 'manage', query: { league: String(leagueId.value) } }))

const title = ref<HTMLElement | null>(null)
const behavior = (): ScrollBehavior =>
  window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth'

function jumpTo(id: string) {
  sectionsOpen.value = false
  const el = document.getElementById(id)
  if (!el) return
  el.scrollIntoView({ behavior: behavior(), block: 'start' })
  el.focus({ preventScroll: true })
}

function toTop() {
  sectionsOpen.value = false
  window.scrollTo({ top: 0, behavior: behavior() })
  title.value?.focus({ preventScroll: true })
}
</script>

<template>
  <div class="rules-page">
    <div class="top">
      <div class="title">
        <h1 ref="title" tabindex="-1">League rules</h1>
        <p v-if="!loading && league" class="muted">
          <template v-if="rules">
            Version {{ rules.version }} · updated {{ shortDate(rules.publishedAt) }} by
            {{ rules.publishedByName }}
          </template>
          <template v-else>No rules published yet</template>
        </p>
      </div>
      <LeagueSelector
        v-if="league && mine"
        :mine="mine"
        :current-id="league.id"
        :current-name="league.name"
        :current-sub="leagueSubLine(league)"
        route-name="rules"
      />
    </div>

    <PageSkeleton v-if="loading" layout="rows" :count="4" />
    <div v-else-if="error" class="error-banner" role="alert">{{ error }}</div>

    <template v-else>
      <div v-if="finished" class="finished-banner" role="note">
        <svg viewBox="0 0 16 16" width="16" height="16" aria-hidden="true">
          <path
            d="M3.5 14V2.5M3.5 3h8l-1.6 2.8L11.5 8.5h-8"
            fill="none"
            stroke="currentColor"
            stroke-width="1.8"
            stroke-linecap="round"
            stroke-linejoin="round"
          />
        </svg>
        <span
          ><strong>This league is finished.</strong> These are its rules as they stood at the
          end.</span
        >
      </div>

      <template v-if="!rules">
        <p class="card muted empty">Your league manager hasn't published any rules yet.</p>
        <p v-if="canManage" class="muted small">
          You manage this league: import a Markdown file on the
          <RouterLink :to="manageLink">Manage page</RouterLink>, Rules tab.
        </p>
      </template>

      <div v-else class="rules-layout">
        <nav class="sections" aria-label="Sections">
          <p class="sections-label" aria-hidden="true">On this page</p>
          <button
            type="button"
            class="sections-toggle"
            :aria-expanded="sectionsOpen"
            aria-controls="rules-sections"
            @click="sectionsOpen = !sectionsOpen"
          >
            <span
              >Sections <span class="count">· {{ topCount }}</span></span
            >
            <svg
              viewBox="0 0 16 16"
              width="16"
              height="16"
              aria-hidden="true"
              :class="{ flipped: sectionsOpen }"
            >
              <path
                d="M4 6l4 4 4-4"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
              />
            </svg>
          </button>
          <ul id="rules-sections" :class="{ open: sectionsOpen }">
            <li v-for="s in sections" :key="s.id" :class="{ sub: s.sub }">
              <a :href="`#${s.id}`" @click.prevent="jumpTo(s.id)">{{ s.text }}</a>
            </li>
          </ul>
          <button type="button" class="to-top" @click="toTop">
            <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
              <path
                d="M8 13V3M3.5 7.5 8 3l4.5 4.5"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
            Return to top
          </button>
        </nav>

        <div class="rules-main">
          <section class="card rules-card" aria-label="Rules">
            <RulesText :blocks="blocks" :anchors="anchors" />
          </section>
          <p v-if="managers || canManage" class="muted small">
            <template v-if="managers">Questions about a rule? Ask {{ managers }}.</template>
            <template v-if="canManage">
              You manage this league: publish a new version on the
              <RouterLink :to="manageLink">Manage page</RouterLink>.
            </template>
          </p>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
.rules-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
  /* where a section heading stops when you jump to it (RulesText reads it) */
  --rules-sticky-offset: 1rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

h1:focus {
  outline: none;
}

.title p {
  margin: 0.25rem 0 0;
}

.top {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1rem 1.5rem;
}

.finished-banner {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  padding: 0.6rem 0.875rem;
  border-radius: 10px;
  background: var(--surface-sunken);
  color: var(--text);
  font-size: 0.9rem;
}

.empty {
  max-width: 48rem;
  margin: 0;
}

.small {
  margin: 0;
  font-size: 0.875rem;
}

/* Desktop: the sections in a column on the left that stays put while the rules scroll. */
.rules-layout {
  display: grid;
  grid-template-columns: 13.75rem minmax(0, 48rem);
  gap: 2rem;
  align-items: start;
}

.sections {
  position: sticky;
  top: 1rem;
  display: flex;
  flex-direction: column;
}

.sections-label {
  margin: 0 0 0.4rem;
  font-size: 0.75rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
}

.sections-toggle {
  display: none;
}

.sections ul {
  list-style: none;
  margin: 0;
  padding: 0;
  font-size: 0.875rem;
}

.sections a {
  display: block;
  padding: 0.3rem 0;
  color: var(--text);
  font-weight: 600;
  text-decoration: none;
}

.sections a:hover {
  color: var(--link-hover);
  text-decoration: underline;
}

.sections .sub a {
  padding-left: 0.875rem;
  color: var(--text-muted);
  font-weight: 400;
}

.to-top {
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  margin-top: 0.875rem;
  min-height: 2.25rem;
  padding: 0 0.75rem;
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 0.875rem;
  font-weight: 600;
  cursor: pointer;
}

.to-top:hover {
  border-color: var(--primary-accent);
}

.rules-main {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  min-width: 0;
}

.rules-card {
  padding: 1.75rem 2rem;
}

@media (max-width: 720px) {
  .rules-page {
    /* the sticky header plus the Sections bar */
    --rules-sticky-offset: calc(var(--header-height, 0px) + 4.75rem);
  }

  h1 {
    font-size: var(--page-title-size-phone);
  }

  .top {
    flex-direction: column;
    align-items: stretch;
    gap: 0.875rem;
  }

  .rules-layout {
    grid-template-columns: minmax(0, 1fr);
    gap: 0.5rem;
  }

  /* Phones: a bar that sticks under the header: Sections (opens the list) and Return to top. */
  .sections {
    top: var(--header-height, 0px);
    z-index: 5;
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    margin: 0 -1rem;
    padding: 0.5rem 1rem;
    background: var(--bg);
  }

  .sections-label {
    display: none;
  }

  .sections-toggle,
  .to-top {
    min-height: 3rem;
    margin: 0;
    background: var(--surface);
    border: 1px solid var(--border);
    color: var(--text);
    font: inherit;
    font-weight: 600;
    cursor: pointer;
  }

  .sections-toggle {
    display: flex;
    align-items: center;
    gap: 0.625rem;
    padding: 0 0.875rem;
    border-right: none;
    border-radius: 12px 0 0 12px;
    text-align: left;
  }

  .sections-toggle > span {
    flex: 1;
  }

  .count {
    font-weight: 400;
    color: var(--text-muted);
  }

  .flipped {
    transform: rotate(180deg);
  }

  .to-top {
    align-self: stretch;
    padding: 0 0.875rem;
    border-radius: 0 12px 12px 0;
    white-space: nowrap;
  }

  .sections ul {
    display: none;
    grid-column: 1 / -1;
    grid-row: 2;
    max-height: 22.5rem;
    overflow-y: auto;
    margin-top: 0.25rem;
    padding: 0.25rem 0.875rem;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 12px;
    font-size: 0.95rem;
  }

  .sections ul.open {
    display: block;
  }

  .sections a {
    padding: 0.7rem 0;
  }

  .rules-card {
    padding: 1.25rem 1.125rem;
  }
}
</style>
