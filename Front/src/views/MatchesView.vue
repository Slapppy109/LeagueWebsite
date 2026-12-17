<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import MatchItem from '@/components/matches/MatchItem.vue'
import PhaseSteps from '@/components/PhaseSteps.vue'
import { armyLine, dayOnly, deadline, leagueSubLine, shortDate, timeLeft } from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'

// Every game in a league: the round being played now (with its "play by" deadline) and the history, one collapsible
// section per round. Rounds start collapsed on "All matches" and open on "My matches". Results are entered on your
// own Player page, so there are no buttons here.
const route = useRoute()
const leagueId = computed(() => Number(route.params.leagueId))

const league = ref<api.LeagueDetail | null>(null)
const data = ref<api.LeagueMatches | null>(null)
const mine = ref<api.MyLeagues>({ active: [], archived: [], managed: [] })
const loading = ref(true)
const error = ref('')

const filter = ref<'all' | 'mine'>('all')
/** Rounds the viewer has opened or closed; the rest follow the filter's default. */
const opened = ref<Record<string, boolean>>({})

// ---- Roster pop-up (lists pasted as text) ----
const rosterSide = ref<api.MatchSide | null>(null)
const closeButton = ref<HTMLButtonElement | null>(null)
let returnFocus: HTMLElement | null = null

watch(
  leagueId,
  async (id) => {
    loading.value = true
    error.value = ''
    opened.value = {}
    rosterSide.value = null
    try {
      const [lg, matches, my] = await Promise.all([
        api.getLeague(id),
        api.getLeagueMatches(id),
        api.getMyLeagues(),
      ])
      league.value = lg
      data.value = matches
      mine.value = my
    } catch (e) {
      error.value =
        e instanceof api.ApiError && e.status === 404
          ? 'League not found.'
          : 'Could not load the matches.'
    } finally {
      loading.value = false
    }
  },
  { immediate: true },
)

watch(filter, () => (opened.value = {}))

const finished = computed(() => league.value?.status === 'Finished')
const current = computed(() => data.value?.current ?? null)
const currentSub = computed(() => (league.value ? leagueSubLine(league.value) : ''))
// A league without phases numbers its rounds without them.
const roundName = (r: api.MatchRound) =>
  league.value?.usesPhases === false
    ? `Round ${r.roundNumber}`
    : `Phase ${r.phaseNumber} · Round ${r.roundNumber}`

const subtitle = computed(() => {
  const c = current.value
  if (c) return `${roundName(c)} · ${c.pointsLimit} pts`
  if (finished.value) return `Final results · ${currentSub.value}`
  return currentSub.value
})

const endedOn = computed(() => {
  const l = league.value
  const end = l?.endDate ?? l?.phases.at(-1)?.endDate ?? null
  return end
    ? new Intl.DateTimeFormat('en-US', {
        month: 'short',
        day: 'numeric',
        year: 'numeric',
        timeZone: 'UTC',
      }).format(new Date(`${end}T00:00:00Z`))
    : ''
})

// ---- History ----
const mineOnly = computed(() => filter.value === 'mine')
const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 'es'}`

/** "Dec 2 – Dec 8" from the round's dates, else the days its games were played. */
function roundDates(r: api.MatchRound): string {
  if (r.startsOn && r.playBy) return `${dayOnly(r.startsOn)} – ${shortDate(r.playBy)}`
  const days = r.matches
    .map((m) => m.playedAt)
    .filter((d): d is string => !!d)
    .sort()
  if (!days.length) return r.startsOn ? `From ${dayOnly(r.startsOn)}` : ''
  const first = shortDate(days[0])
  const last = shortDate(days.at(-1))
  return first === last ? first : `${first} – ${last}`
}

/** "Bye: Kat Lind", "Byes: Kat Lind, Sam Okoro", or just a count when a round has more (rare). */
function byeText(byes: api.PlayerRef[]): string {
  if (!byes.length) return ''
  if (byes.length === 1) return `Bye: ${byes[0]!.displayName}`
  if (byes.length === 2) return `Byes: ${byes.map((b) => b.displayName).join(', ')}`
  return `Byes: ${byes.length} players`
}

/** "You: Won 75–40" for the viewer's game in a round, if it has a result. */
function myResult(r: api.MatchRound): string {
  const m = r.matches.find((x) => x.isMine && x.state !== 'NotPlayed')
  if (!m) return ''
  const me = m.player1.isMe ? m.player1 : m.player2
  const them = m.player1.isMe ? m.player2 : m.player1
  const result = m.winnerId === null ? 'Draw' : m.winnerId === me.playerId ? 'Won' : 'Lost'
  return `You: ${result} ${me.vp ?? 0}–${them.vp ?? 0}`
}

const rounds = computed(() =>
  (data.value?.rounds ?? [])
    .map((r) => {
      const matches = mineOnly.value ? r.matches.filter((m) => m.isMine) : r.matches
      const key = `${r.phaseId}-${r.roundNumber}`
      const expanded = opened.value[key] ?? mineOnly.value
      const sub = [
        mineOnly.value ? '' : plural(matches.length, 'match'),
        myResult(r),
        roundDates(r),
        mineOnly.value ? '' : byeText(r.byes),
      ]
        .filter(Boolean)
        .join(' · ')
      return { key, label: roundName(r), sub, matches, expanded }
    })
    .filter((r) => r.matches.length),
)

function toggle(key: string, expanded: boolean) {
  opened.value = { ...opened.value, [key]: !expanded }
}

const historyCount = computed(() => {
  const n = data.value?.playedCount ?? 0
  return `${plural(n, 'match')} played${mineOnly.value ? ' · showing yours' : ''}`
})
const noHistoryText = computed(() =>
  mineOnly.value ? "You haven't played in this league yet." : 'No matches played yet.',
)

async function openRoster(side: api.MatchSide) {
  returnFocus = document.activeElement as HTMLElement | null
  rosterSide.value = side
  await nextTick()
  closeButton.value?.focus()
}

function closeRoster() {
  rosterSide.value = null
  returnFocus?.focus()
  returnFocus = null
}

const rosterSub = computed(() => {
  const s = rosterSide.value
  if (!s) return ''
  return [
    armyLine(s.faction, s.forceDisposition),
    s.roster?.detachment,
    s.roster ? `${s.roster.totalPoints} pts` : '',
  ]
    .filter(Boolean)
    .join(' · ')
})

const playerLink = (p: api.PlayerRef) => ({
  name: 'player',
  params: { leagueId: leagueId.value, playerId: p.playerId },
})
</script>

<template>
  <div class="matches-page">
    <div class="top">
      <div class="title">
        <h1>Matches</h1>
        <p v-if="league && !loading" class="muted">
          {{ subtitle }} ·
          <RouterLink :to="{ name: 'rules', params: { leagueId: league.id } }">League rules</RouterLink>
        </p>
      </div>
      <LeagueSelector
        v-if="league"
        :mine="mine"
        :current-id="league.id"
        :current-name="league.name"
        :current-sub="currentSub"
        route-name="matches"
      />
    </div>

    <PageSkeleton v-if="loading && !data" layout="matches" />
    <div v-else-if="error" class="error-banner" role="alert">{{ error }}</div>

    <template v-else-if="league && data">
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
          ><strong>This league is finished.</strong>
          {{ endedOn ? `It ended on ${endedOn}.` : '' }} Every match it played is below.</span
        >
      </div>

      <!-- Current round -->
      <section v-if="current" class="list-card" aria-labelledby="current-title">
        <div class="card-top">
          <div>
            <p class="kicker">Current round</p>
            <h2 id="current-title">{{ roundName(current) }}</h2>
            <PhaseSteps
              v-if="league.usesPhases"
              class="round-phase"
              :count="league.phases.length"
              :current="current.phaseNumber"
              :limits="league.phases.map((p) => p.pointsLimit)"
            />
          </div>
          <div v-if="current.playBy" class="deadline">
            <svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true">
              <circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="1.8" />
              <path
                d="M12 7v5l3 2"
                fill="none"
                stroke="currentColor"
                stroke-width="1.8"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
            <div>
              <div class="muted small">Play by</div>
              <div class="due">
                <time :datetime="current.playBy">{{ deadline(current.playBy) }}</time>
                <span class="left"> · {{ timeLeft(current.playBy) }}</span>
              </div>
            </div>
          </div>
        </div>
        <ul class="games">
          <MatchItem
            v-for="m in current.matches"
            :key="m.matchId"
            :match="m"
            :league-id="league.id"
            current
            @roster="openRoster"
          />
        </ul>
        <p v-if="current.byes.length > 3" class="byes muted">
          {{ current.byes.length }} players have a bye this round.
        </p>
        <p v-else-if="current.byes.length" class="byes muted">
          <template v-for="(b, i) in current.byes" :key="b.playerId"
            ><template v-if="i > 0">{{ i === current.byes.length - 1 ? ' and ' : ', ' }}</template
            ><RouterLink :to="playerLink(b)">{{ b.displayName }}</RouterLink
            ><template v-if="b.isMe"> (you)</template></template
          >
          {{
            current.byes.length === 1
              ? 'has a bye this round (odd number of players).'
              : 'have a bye this round.'
          }}
        </p>
      </section>

      <section v-else-if="!finished" class="list-card quiet" aria-label="Current round">
        <p class="muted">
          {{
            league.status === 'Draft'
              ? "The league hasn't started yet. The first round will show up here."
              : league.currentRound
                ? `Round ${league.currentRound.roundNumber} hasn't been drawn yet. Its games will show up here once it is.`
                : 'No round is being played right now. The next one will show up here once it is drawn.'
          }}
        </p>
      </section>

      <!-- History -->
      <section class="list-card" aria-labelledby="history-title">
        <div class="card-top">
          <div>
            <h2 id="history-title">History</h2>
            <p class="muted small count">{{ historyCount }}</p>
          </div>
          <div role="group" aria-label="Show" class="segmented">
            <button type="button" :aria-pressed="!mineOnly" @click="filter = 'all'">
              All matches
            </button>
            <button type="button" :aria-pressed="mineOnly" @click="filter = 'mine'">
              My matches
            </button>
          </div>
        </div>

        <div
          v-if="rounds.length"
          class="rounds"
          role="region"
          aria-label="Rounds played"
          tabindex="0"
        >
          <template v-for="r in rounds" :key="r.key">
            <h3>
              <button
                type="button"
                class="round-toggle"
                :aria-expanded="r.expanded"
                :aria-controls="`round-${r.key}`"
                @click="toggle(r.key, r.expanded)"
              >
                <svg
                  viewBox="0 0 16 16"
                  width="14"
                  height="14"
                  aria-hidden="true"
                  class="chevron"
                  :class="{ open: r.expanded }"
                >
                  <path
                    d="M6 4l4 4-4 4"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="2"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  />
                </svg>
                <span class="round-text">
                  <strong>{{ r.label }}</strong>
                  <span class="muted">{{ r.sub }}</span>
                </span>
              </button>
            </h3>
            <ul v-show="r.expanded" :id="`round-${r.key}`" class="games round-games">
              <MatchItem
                v-for="m in r.matches"
                :key="m.matchId"
                :match="m"
                :league-id="league.id"
                @roster="openRoster"
              />
            </ul>
          </template>
        </div>
        <p v-else class="empty muted">{{ noHistoryText }}</p>
      </section>
    </template>

    <!-- Roster pop-up -->
    <div
      v-if="rosterSide"
      class="dialog-backdrop"
      @click.self="closeRoster"
      @keydown.esc="closeRoster"
    >
      <div
        class="dialog roster-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="roster-title"
      >
        <div class="dialog-head">
          <div>
            <h2 id="roster-title">
              {{ rosterSide.displayName }}{{ rosterSide.isMe ? ' (you)' : '' }} · roster
            </h2>
            <p class="muted small">{{ rosterSub }}</p>
          </div>
        </div>
        <pre class="list-text">{{ rosterSide.roster?.listText }}</pre>
        <p v-if="rosterSide.roster?.listUrl" class="small">
          <a :href="rosterSide.roster.listUrl" target="_blank" rel="noopener noreferrer"
            >Open the list builder link ↗<span class="visually-hidden">
              (opens in a new tab)</span
            ></a
          >
        </p>
        <div class="btn-row">
          <button ref="closeButton" type="button" class="btn" @click="closeRoster">Close</button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.round-phase {
  width: 15rem;
  max-width: 100%;
  margin-top: 0.6rem;
}

.matches-page {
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

.small {
  font-size: 0.85rem;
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

.finished-banner svg {
  flex-shrink: 0;
}

.list-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 12px;
  overflow: hidden;
}

.list-card.quiet p {
  margin: 0;
  padding: 1rem 1.25rem;
}

.card-top {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem 1rem;
  padding: 1rem 1.25rem;
}

.card-top h2 {
  margin: 0;
  font-size: 1.35rem;
}

.kicker {
  margin: 0 0 0.1rem;
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--text-accent);
}

.count {
  margin: 0;
}

.deadline {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  padding: 0.5rem 0.75rem;
  border-radius: 10px;
  background: var(--surface);
  border: 1px solid var(--border);
  line-height: 1.3;
}

.deadline svg {
  flex-shrink: 0;
  color: var(--text-accent);
}

.due {
  font-weight: 700;
  font-size: 0.9rem;
}

.due .left {
  font-weight: 600;
  color: var(--text-attention);
}

.games {
  list-style: none;
  margin: 0;
  padding: 0;
}

.byes {
  margin: 0;
  padding: 0.75rem 1.25rem;
  border-top: 1px solid var(--border);
  font-size: 0.9rem;
}

/* All matches / My matches */
.segmented {
  display: inline-flex;
  gap: 3px;
  padding: 3px;
  border-radius: 8px;
  background: var(--surface-sunken);
}

.segmented button {
  min-height: 2.25rem;
  padding: 0 0.75rem;
  border: none;
  border-radius: 6px;
  background: transparent;
  color: var(--text-muted);
  font: inherit;
  font-size: 0.9rem;
  cursor: pointer;
}

.segmented button[aria-pressed='true'] {
  background: var(--surface);
  color: var(--text);
  font-weight: 600;
  box-shadow: var(--shadow-raised);
}

/* The rounds scroll inside the card once there are many. */
.rounds {
  max-height: 620px;
  overflow-y: auto;
  overscroll-behavior: contain;
  border-top: 1px solid var(--border);
}

.rounds:focus-visible {
  outline: 2px solid var(--focus-ring);
  outline-offset: -2px;
}

.rounds h3 {
  margin: 0;
  font-size: 0.85rem;
}

.round-toggle {
  width: 100%;
  min-height: 2.75rem;
  display: flex;
  align-items: center;
  gap: 0.6rem;
  padding: 0.5rem 1.25rem;
  background: var(--surface);
  border: none;
  border-bottom: 1px solid var(--border);
  color: var(--text);
  font: inherit;
  font-size: 0.85rem;
  text-align: left;
  cursor: pointer;
}

.round-toggle:hover {
  background: var(--accent-soft);
}

.round-text {
  font-weight: 400; /* the round name is bold, its summary isn't */
  flex: 1;
  min-width: 0;
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  gap: 0.1rem 0.75rem;
}

.chevron {
  flex-shrink: 0;
  transition: transform 0.15s;
}

.chevron.open {
  transform: rotate(90deg);
}

@media (prefers-reduced-motion: reduce) {
  .chevron {
    transition: none;
  }
}

.round-games {
  border-bottom: 1px solid var(--border);
}

/* The first game sits right under the round header, which already has a border. */
.round-games > :first-child {
  border-top: none;
}

.empty {
  margin: 0;
  padding: 1rem 1.25rem;
  border-top: 1px solid var(--border);
}

/* Roster pop-up */
.roster-dialog {
  max-width: 34rem;
}

.dialog-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.75rem;
}

.dialog-head h2 {
  font-size: 1.25rem;
}

.dialog-head p {
  margin: 0.15rem 0 0;
}

.list-text {
  margin: 0.9rem 0 0;
  padding: 0.75rem 0.875rem;
  max-height: 20rem;
  overflow: auto;
  white-space: pre-wrap;
  border-radius: 8px;
  background: var(--surface-sunken);
  border: 1px solid var(--border);
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.85rem;
  line-height: 1.55;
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

  .card-top {
    padding: 0.875rem;
  }

  .card-top h2 {
    font-size: 1.25rem;
  }

  .byes,
  .list-card.quiet p,
  .empty {
    padding: 0.75rem 0.875rem;
  }

  .round-toggle {
    padding: 0.5rem 0.875rem;
  }

  .rounds {
    max-height: 560px;
  }
}
</style>
