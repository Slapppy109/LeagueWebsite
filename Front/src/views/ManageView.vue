<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import PageSkeleton from '@/components/PageSkeleton.vue'
import DisputesTab from '@/components/manage/DisputesTab.vue'
import PaintTab from '@/components/manage/PaintTab.vue'
import PairingsTab from '@/components/manage/PairingsTab.vue'
import PointsTab from '@/components/manage/PointsTab.vue'
import RulesTab from '@/components/manage/RulesTab.vue'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'
import { leagueSubLine } from '@/utils/format'

// The Manage page: a league manager's (or site admin's) tools for one league, in four tabs. ?league= picks the
// league (from the ones you manage), ?tab= the tab. Each tab loads its own data; the API checks permission again.
const auth = useAuthStore()
const leagueStore = useLeagueStore()
const route = useRoute()
const router = useRouter()

type Tab = 'paint' | 'pairings' | 'disputes' | 'points' | 'rules'
const TABS: { id: Tab; label: string }[] = [
  { id: 'paint', label: 'Paint points' },
  { id: 'pairings', label: 'Pairings' },
  { id: 'disputes', label: 'Disputes' },
  { id: 'points', label: 'League points' },
  { id: 'rules', label: 'Rules' },
]

const mine = ref<api.MyLeagues | null>(null)
const league = ref<api.LeagueDetail | null>(null)
const loadError = ref('')
const loadingLeague = ref(false)
/** Open disputes, for the tab's label; kept up to date by the Disputes tab. */
const disputeCount = ref(0)
const notice = ref('')

// ---- Which league ----
// Site admins manage every league; everyone else, the leagues where they're a manager.
const allowedIds = computed(() => {
  const m = mine.value
  if (!m || !auth.user) return []
  if (auth.user.isAdmin) return [...m.active, ...m.archived, ...m.managed].map((l) => l.leagueId)
  return auth.user.leagues.filter((l) => l.role === 'Manager').map((l) => l.leagueId)
})
const leagueId = computed<number | null>(() => {
  const allowed = allowedIds.value
  const asked = Number(route.query.league)
  if (allowed.includes(asked)) return asked
  const picked = leagueStore.pick(allowed)
  if (picked !== null) return picked
  // Else the most recently started running league you manage, else any.
  const m = mine.value
  const running = [...(m?.active ?? []), ...(m?.managed ?? [])]
    .filter((l) => allowed.includes(l.leagueId) && l.status !== 'Finished')
    .sort((a, b) => (b.startDate ?? '').localeCompare(a.startDate ?? ''))
  return running[0]?.leagueId ?? allowed[0] ?? null
})

onMounted(async () => {
  if (!auth.canInvite) return
  try {
    mine.value = await api.getMyLeagues()
  } catch (e) {
    loadError.value = message(e, 'Could not load your leagues.')
  }
})

watch(
  leagueId,
  async (id) => {
    notice.value = ''
    if (id === null) return
    if (route.query.league !== undefined) leagueStore.select(id)
    loadingLeague.value = true
    loadError.value = ''
    try {
      league.value = await api.getLeague(id)
      disputeCount.value = 0
      void api.getDisputes(id).then((d) => (disputeCount.value = d.length), () => {})
    } catch (e) {
      league.value = null
      loadError.value = message(e, 'Could not load the league.')
    } finally {
      loadingLeague.value = false
    }
  },
  { immediate: true },
)

function message(e: unknown, fallback: string) {
  return e instanceof api.ApiError && e.message ? e.message : fallback
}

// ---- Tabs ----
// A league without phases has no painting, so no Paint points tab.
const tabs = computed(() => TABS.filter((t) => t.id !== 'paint' || league.value?.usesPhases !== false))
const tab = computed<Tab>(() => {
  const asked = tabs.value.find((t) => t.id === route.query.tab)
  return asked?.id ?? tabs.value[0]!.id
})
function pickTab(t: Tab) {
  notice.value = ''
  void router.replace({ query: { ...route.query, tab: t } })
}
</script>

<template>
  <div class="manage-page">
    <div class="top">
      <div class="title">
        <h1>Manage league</h1>
        <p v-if="league" class="muted league-line">{{ leagueSubLine(league) }}</p>
      </div>
      <LeagueSelector
        v-if="mine && leagueId !== null && league"
        :mine="mine"
        :current-id="leagueId"
        :current-name="league.name"
        :current-sub="leagueSubLine(league)"
        route-name="manage"
        :allowed="allowedIds"
      />
    </div>

    <section v-if="!auth.canInvite" class="card no-access">
      <svg
        aria-hidden="true"
        width="32"
        height="32"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="1.8"
        stroke-linecap="round"
        stroke-linejoin="round"
      >
        <rect x="5" y="11" width="14" height="10" rx="2" />
        <path d="M8 11V8a4 4 0 0 1 8 0v3" />
      </svg>
      <h2>Only league managers can manage a league</h2>
      <p class="muted">Paint points, pairings and league points are set by your league manager.</p>
      <RouterLink to="/leagues" class="btn">Back to My leagues</RouterLink>
    </section>

    <template v-else>
      <div v-if="loadError" class="error-banner" role="alert">{{ loadError }}</div>
      <PageSkeleton v-else-if="!mine || (leagueId !== null && (!league || loadingLeague))" layout="admin" />
      <p v-else-if="leagueId === null" class="card muted">You don't manage a league yet.</p>

      <template v-else-if="league">
        <div class="segmented tabs" role="group" aria-label="Manage section">
          <button
            v-for="t in tabs"
            :key="t.id"
            type="button"
            :aria-pressed="tab === t.id"
            @click="pickTab(t.id)"
          >
            {{ t.label }}<template v-if="t.id === 'disputes' && disputeCount"> ({{ disputeCount }})</template>
          </button>
        </div>

        <div v-if="notice" class="status-box notice" role="status">
          <span>{{ notice }}</span>
          <button type="button" class="link-button" @click="notice = ''">Dismiss</button>
        </div>

        <PaintTab v-if="tab === 'paint'" :key="`paint-${league.id}`" :league-id="league.id" @notice="notice = $event" />
        <PairingsTab
          v-else-if="tab === 'pairings'"
          :key="`pairings-${league.id}`"
          :league-id="league.id"
          @notice="notice = $event"
        />
        <PointsTab
          v-else-if="tab === 'points'"
          :key="`points-${league.id}`"
          :league-id="league.id"
          @notice="notice = $event"
        />
        <DisputesTab
          v-else-if="tab === 'disputes'"
          :key="`disputes-${league.id}`"
          :league-id="league.id"
          :uses-phases="league.usesPhases"
          @notice="notice = $event"
          @count="disputeCount = $event"
        />
        <RulesTab v-else :key="`rules-${league.id}`" :league-id="league.id" @notice="notice = $event" />
      </template>
    </template>
  </div>
</template>

<style scoped>
.manage-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

.league-line {
  margin: 0.25rem 0 0;
}

.top {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1rem 1.5rem;
}

.no-access {
  padding: 1.75rem 1.5rem;
  text-align: center;
  color: var(--text-muted);
}

.no-access h2 {
  margin: 0.5rem 0 0.25rem;
  font-size: 1.35rem;
  color: var(--text);
}

.no-access p {
  margin: 0 0 1rem;
}

.notice {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 1rem;
}

@media (max-width: 720px) {
  h1 {
    font-size: var(--page-title-size-phone);
  }

  .top {
    flex-direction: column;
    align-items: stretch;
    gap: 0.875rem;
  }

  /* Four tabs on a phone: two by two, at equal width. */
  .tabs {
    display: grid;
    grid-template-columns: 1fr 1fr;
    align-self: stretch;
  }
}
</style>
