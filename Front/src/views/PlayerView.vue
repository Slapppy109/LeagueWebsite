<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import * as api from '@/api/client'
import { useNotificationsStore } from '@/stores/notifications'
import PlayerCard from '@/components/player/PlayerCard.vue'
import OverviewTab from '@/components/player/OverviewTab.vue'
import MatchesTab from '@/components/player/MatchesTab.vue'
import RosterTab from '@/components/player/RosterTab.vue'
import PaintingTab from '@/components/player/PaintingTab.vue'
import PageSkeleton from '@/components/PageSkeleton.vue'

// Player page: card on top, then tabs. Everyone in the league can view it; only the owner sees the
// edit / submit / upload buttons (the API says so with isMe / canEdit / canSubmit / canUpload, and checks again).
const route = useRoute()
const router = useRouter()
const notifications = useNotificationsStore()

const TABS = ['Overview', 'Matches', 'Roster', 'Painting'] as const
type Tab = (typeof TABS)[number]

const leagueId = computed(() => Number(route.params.leagueId))
const playerId = computed(() => Number(route.params.playerId))
const league = ref<api.LeagueDetail | null>(null)
// A league without phases has no painting, so no Painting tab.
const tabs = computed<readonly Tab[]>(() =>
  league.value?.usesPhases === false ? TABS.filter((t) => t !== 'Painting') : TABS,
)
const tab = computed<Tab>(() => {
  const wanted = String(route.query.tab ?? '').toLowerCase()
  return tabs.value.find((t) => t.toLowerCase() === wanted) ?? 'Overview'
})

function selectTab(name: Tab) {
  void router.replace({
    query: { ...route.query, tab: name === 'Overview' ? undefined : name.toLowerCase() },
  })
}

const tabButtons = ref<HTMLButtonElement[]>([])
function onTabKey(event: KeyboardEvent, index: number) {
  const step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0
  if (!step) return
  event.preventDefault()
  const next = (index + step + tabs.value.length) % tabs.value.length
  selectTab(tabs.value[next]!)
  tabButtons.value[next]?.focus()
}

const summary = ref<api.PlayerSummary | null>(null)
const history = ref<api.EloHistory | null>(null)
const matches = ref<api.PlayerMatches | null>(null)
const rosters = ref<api.PlayerRosters | null>(null)
const painting = ref<api.PaintPhase[] | null>(null)
const loading = ref(true)
const error = ref('')

let loadId = 0
async function load(showSpinner = true) {
  const id = ++loadId
  if (showSpinner) loading.value = true
  error.value = ''
  const l = leagueId.value
  const p = playerId.value
  try {
    const [lg, sm, eh, mt, rs, pt] = await Promise.all([
      api.getLeague(l),
      api.getPlayerSummary(l, p),
      api.getEloHistory(l, p),
      api.getPlayerMatches(l, p),
      api.getPlayerRosters(l, p),
      api.getPlayerPainting(l, p),
    ])
    if (id !== loadId) return // a newer load started (e.g. clicked through to the opponent)
    league.value = lg
    summary.value = sm
    history.value = eh
    matches.value = mt
    rosters.value = rs
    painting.value = pt
  } catch (e) {
    if (id !== loadId) return
    error.value =
      e instanceof api.ApiError && e.status === 404
        ? "This player isn't in this league."
        : e instanceof api.ApiError
          ? e.message
          : 'Could not load this player. Is the API running?'
  } finally {
    if (id === loadId) loading.value = false
  }
}

// Load the page for the league and player in the address, and again when either changes (another player's link).
watch([leagueId, playerId], () => load(), { immediate: true })
// A result confirmed or disputed from the bell changes Elo, points and the match list.
watch(
  () => notifications.matchesChanged,
  () => load(false),
)

// After the player changes something here, reload quietly and update the bell.
function onChanged() {
  void load(false)
  void notifications.refresh()
}

const ready = computed(
  () =>
    league.value &&
    summary.value &&
    history.value &&
    matches.value &&
    rosters.value &&
    painting.value,
)
</script>

<template>
  <div class="player-page">
    <PageSkeleton v-if="loading && !ready" layout="player" />
    <div v-else-if="error && !ready" class="error-banner" role="alert">{{ error }}</div>

    <template v-if="ready && league && summary && history && matches && rosters && painting">
      <!-- Phones: just a way back to the list, as in the phone mockup. -->
      <RouterLink :to="{ name: 'players', params: { leagueId: league.id } }" class="back-link hit"
        ><span aria-hidden="true">‹</span> Players</RouterLink
      >
      <nav class="crumbs" aria-label="Breadcrumb">
        <RouterLink :to="{ name: 'players', params: { leagueId: league.id } }" class="hit">{{
          league.name
        }}</RouterLink>
        <span aria-hidden="true"> › </span>
        <RouterLink :to="{ name: 'players', params: { leagueId: league.id } }" class="hit"
          >Players</RouterLink
        >
        <span aria-hidden="true"> › </span>
        <span aria-current="page">{{ summary.displayName }}</span>
      </nav>

      <div v-if="error" class="error-banner" role="alert">{{ error }}</div>

      <PlayerCard :summary="summary" :league="league" />

      <div class="tabs" role="tablist" aria-label="Player sections">
        <button
          v-for="(name, i) in tabs"
          :id="`tab-${name}`"
          :key="name"
          ref="tabButtons"
          type="button"
          role="tab"
          :aria-selected="tab === name"
          :aria-controls="`panel-${name}`"
          :tabindex="tab === name ? 0 : -1"
          :class="{ active: tab === name }"
          @click="selectTab(name)"
          @keydown="onTabKey($event, i)"
        >
          {{ name }}
        </button>
      </div>

      <div :id="`panel-${tab}`" role="tabpanel" :aria-labelledby="`tab-${tab}`">
        <OverviewTab
          v-if="tab === 'Overview'"
          :league="league"
          :summary="summary"
          :history="history"
          :matches="matches"
          @show-matches="selectTab('Matches')"
          @show-painting="selectTab('Painting')"
        />
        <MatchesTab
          v-else-if="tab === 'Matches'"
          :league="league"
          :matches="matches"
          :is-me="summary.isMe"
          @changed="onChanged"
        />
        <RosterTab
          v-else-if="tab === 'Roster'"
          :league="league"
          :rosters="rosters"
          :is-me="summary.isMe"
          @changed="onChanged"
        />
        <PaintingTab
          v-else
          :league="league"
          :painting="painting"
          :summary="summary"
          @changed="onChanged"
        />
      </div>
    </template>
  </div>
</template>

<style scoped>
.player-page {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.crumbs {
  font-size: 0.85rem;
  color: var(--text-muted);
}

.crumbs a {
  color: var(--link);
}

.tabs {
  display: flex;
  gap: 0.25rem;
  border-bottom: 1px solid var(--border);
  overflow-x: auto;
  scrollbar-width: none;
}

.tabs button {
  background: none;
  border: none;
  border-bottom: 3px solid transparent;
  margin-bottom: -1px;
  padding: 0.75rem 1rem;
  min-height: 2.75rem;
  font: inherit;
  font-size: 0.95rem;
  color: var(--text-muted);
  cursor: pointer;
  white-space: nowrap;
}

.tabs button:hover {
  color: var(--text);
}

.tabs button.active {
  border-bottom-color: var(--primary-accent);
  color: var(--text);
  font-weight: 600;
}

.error-banner {
  margin: 0;
}

/* Phones: the four tabs share the width, so none is cut off at the edge. */
/* Phones: the tabs stay on screen (under the sticky header) while you scroll a long tab. */
@media (max-width: 720px) {
  .tabs {
    position: sticky;
    top: var(--header-height, 0px);
    z-index: 20;
    margin: 0 -1rem;
    padding: 0 1rem;
    background: var(--bg);
  }
}

.back-link {
  display: none;
  align-self: flex-start;
  font-size: 0.95rem;
  color: var(--link);
}

/* Phones, as in the phone mockup: a back link instead of the breadcrumb, and the tabs as one segmented control. */
@media (max-width: 560px) {
  .crumbs {
    display: none;
  }

  .back-link {
    display: inline-block;
  }

  .tabs {
    gap: 0.25rem;
    margin: 0;
    padding: 0.25rem;
    border: none;
    border-radius: 12px;
    background: var(--surface-sunken);
  }

  .tabs button {
    flex: 1 1 0;
    margin: 0;
    padding: 0.5rem 0.25rem;
    min-height: 2.5rem;
    border: none;
    border-radius: 9px;
    font-size: 0.9rem;
  }

  .tabs button.active {
    background: var(--surface);
    box-shadow: var(--shadow-raised);
  }
}
</style>
