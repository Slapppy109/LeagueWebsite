<script setup lang="ts">
import { computed, onWatcherCleanup, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { RouterLink, useRoute } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import {
  anyDraws,
  armyLine,
  elo,
  initials,
  leagueSubLine,
  recordLabel,
  recordText,
} from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'
import { useLeagueStore } from '@/stores/league'

// Everyone in a league, ranked by league points, with a switcher for your other leagues in the corner.
// A finished league shows its final standings and the champion.
const route = useRoute()
const leagueId = computed(() => Number(route.params.leagueId))

const league = ref<api.LeagueDetail | null>(null)
const players = ref<api.PlayerListItem[]>([])
const leagueStore = useLeagueStore()
const { mine } = storeToRefs(leagueStore)
const loading = ref(true)
const error = ref('')

// Load the league's players whenever the league in the address changes (the selector navigates).
watch(
  leagueId,
  async (id) => {
    // A newer league picked while this one loaded: its answer is dropped.
    let stale = false
    onWatcherCleanup(() => (stale = true))
    loading.value = true
    error.value = ''
    try {
      const [lg, list] = await Promise.all([
        api.getLeague(id),
        api.getPlayers(id),
        leagueStore.loadMine(),
      ])
      if (stale) return
      league.value = lg
      players.value = list
    } catch (e) {
      if (stale) return
      error.value =
        e instanceof api.ApiError && e.status === 404
          ? 'League not found.'
          : 'Could not load the players.'
    } finally {
      if (!stale) loading.value = false
    }
  },
  { immediate: true },
)

const finished = computed(() => league.value?.status === 'Finished')
const currentSub = computed(() => (league.value ? leagueSubLine(league.value) : ''))
const countLine = computed(
  () =>
    `${players.value.length} ${finished.value ? 'players' : 'active players'} · ranked by league points`,
)
// The draw column only appears once someone in the league has drawn; then everyone's record shows it.
const showDraws = computed(() => anyDraws(players.value.map((p) => p.record)))
const record = (p: api.PlayerListItem) => recordText(p.record, showDraws.value)
const isChampion = (p: api.PlayerListItem) => finished.value && p.position === 1
const playerLink = (p: api.PlayerListItem) => ({
  name: 'player',
  params: { leagueId: leagueId.value, playerId: p.playerId },
})
</script>

<template>
  <div class="players-page">
    <div class="top">
      <div class="title">
        <h1>Players</h1>
        <p v-if="league && !loading" class="muted">{{ countLine }}</p>
      </div>
      <LeagueSelector
        v-if="league && mine"
        :mine="mine"
        :current-id="league.id"
        :current-name="league.name"
        :current-sub="currentSub"
      />
    </div>

    <PageSkeleton v-if="loading && !league" layout="players" />
    <div v-else-if="error" class="error-banner" role="alert">{{ error }}</div>

    <template v-else-if="league">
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
        <span><strong>This league is finished.</strong> These are the final standings.</span>
      </div>

      <section class="list-card" aria-labelledby="standings-title">
        <h2 id="standings-title">{{ finished ? 'Final standings' : 'Standings' }}</h2>
        <p v-if="!players.length" class="empty muted">No players yet.</p>

        <!-- Desktop: table -->
        <div v-else class="table-scroll desktop">
          <table class="data-table players-table">
            <thead>
              <tr>
                <th class="num rank">#</th>
                <th>Player</th>
                <th>Faction</th>
                <th class="num">League points</th>
                <th class="num">{{ recordLabel(showDraws) }}</th>
                <th class="num">Elo</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="p in players" :key="p.playerId" :class="{ me: p.isMe }">
                <td class="num rank">
                  <strong>{{ p.position || '—' }}</strong>
                </td>
                <td>
                  <span class="who">
                    <span class="avatar" aria-hidden="true">{{ initials(p.displayName) }}</span>
                    <RouterLink :to="playerLink(p)" class="name">{{ p.displayName }}</RouterLink>
                    <span v-if="p.isMe" class="muted small">(you)</span>
                    <span v-if="p.role === 'Manager'" class="pill pill-warn">Manager</span>
                    <span v-if="isChampion(p)" class="pill pill-warn">Champion</span>
                  </span>
                </td>
                <td class="muted">
                  {{ armyLine(p.faction, p.forceDisposition) || 'No roster yet' }}
                </td>
                <td class="num">
                  <strong>{{ p.leaguePoints }}</strong>
                </td>
                <td class="num">{{ record(p) }}</td>
                <td class="num">{{ elo(p.elo) }}</td>
              </tr>
            </tbody>
          </table>
        </div>

        <!-- Phone: one compact row per player -->
        <ol v-if="players.length" class="phone">
          <li v-for="p in players" :key="p.playerId" :class="{ me: p.isMe }">
            <span class="rank-num">{{ p.position || '—' }}</span>
            <span class="avatar" aria-hidden="true">{{ initials(p.displayName) }}</span>
            <span class="middle">
              <span class="who">
                <RouterLink :to="playerLink(p)" class="name row-link">{{
                  p.displayName
                }}</RouterLink>
                <span v-if="p.isMe" class="muted small">(you)</span>
                <span v-if="p.role === 'Manager'" class="pill pill-warn">Manager</span>
                <span v-if="isChampion(p)" class="pill pill-warn">Champion</span>
              </span>
              <span class="muted small"
                >{{ armyLine(p.faction, p.forceDisposition) || 'No roster yet' }} ·
                <span class="record">{{ record(p) }}</span></span
              >
            </span>
            <span class="right">
              <strong>{{ p.leaguePoints }} LP</strong>
              <span class="muted small">Elo {{ elo(p.elo) }}</span>
            </span>
          </li>
        </ol>
      </section>
    </template>
  </div>
</template>

<style scoped>
.players-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

.top {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1.5rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

.title p {
  margin: 0.25rem 0 0;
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

.list-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 12px;
  overflow: hidden;
}

.list-card h2 {
  margin: 0;
  padding: 0.875rem 1.25rem;
  font-size: 1.25rem;
}

.empty {
  margin: 0;
  padding: 0 1.25rem 1rem;
}

.desktop {
  margin: 0;
  padding: 0;
}

.players-table th,
.players-table td {
  padding-left: 0.75rem;
  padding-right: 0.75rem;
}

.players-table th:first-child,
.players-table td:first-child {
  padding-left: 1.25rem;
}

.players-table th:last-child,
.players-table td:last-child {
  padding-right: 1.25rem;
}

.rank {
  width: 3rem;
}

/* The player column takes only the room its names need, so the faction sits right next to it. */
.players-table th:nth-child(2),
.players-table td:nth-child(2) {
  width: 1%;
  white-space: nowrap;
  padding-right: 2.5rem;
}

.who {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 0.6rem;
}

/* The table cell shrinks to its content, so a wrapping row would put each item on its own line. */
.players-table .who {
  flex-wrap: nowrap;
}

.avatar {
  width: 2rem;
  height: 2rem;
  border-radius: 50%;
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 0.75rem;
  font-weight: 700;
  background: var(--avatar-bg);
  color: var(--avatar-text);
}

.name {
  font-weight: 600;
  color: var(--text);
}

.me {
  background: var(--highlight-bg);
}

.small {
  font-size: 0.85rem;
}

.phone {
  display: none;
  list-style: none;
  margin: 0;
  padding: 0;
}

.phone li {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.7rem 0.875rem;
  border-top: 1px solid var(--border);
  position: relative; /* the name link covers the whole row (see .row-link) */
}

/* The player's name stretches its tap area over the whole row, so tapping anywhere on it opens the player. */
.row-link::after {
  content: '';
  position: absolute;
  inset: 0;
}

.phone li:active {
  background: var(--accent-soft);
}

.rank-num {
  width: 1.4rem;
  text-align: right;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}

.middle {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
}

/* A record like 9–2–0 never breaks across lines. */
.record {
  white-space: nowrap;
}

.right {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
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

  .list-card h2 {
    padding: 0.75rem 0.875rem;
  }

  .desktop {
    display: none;
  }

  .phone {
    display: block;
  }
}
</style>
