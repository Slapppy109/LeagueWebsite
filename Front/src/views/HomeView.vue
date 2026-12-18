<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import {
  ApiError,
  getHealth,
  getMyInvites,
  getMyLeagues,
  type InviteForMe,
  type MyActiveLeague,
  type MyLeagues,
  type MyManagedLeague,
} from '@/api/client'
import PhaseSteps from '@/components/PhaseSteps.vue'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'
import {
  anyDraws,
  armyLine,
  dateRange,
  dayOnly,
  elo,
  eloChange,
  recordLabel,
  recordText,
  roundLine,
  shortDate,
} from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'

// Home page: the leagues you play in or manage. Active ones as cards, finished ones in a collapsed "Archived" list.
const notifications = useNotificationsStore()
const auth = useAuthStore()

const leagues = ref<MyLeagues | null>(null)
const loading = ref(true)
const error = ref('')
const archivedOpen = ref(false)
const managedOpen = ref(false) // Leagues you manage (site admins): closed until asked for

async function load(showSpinner = true) {
  if (showSpinner) loading.value = true
  try {
    const [mine, waiting] = await Promise.all([getMyLeagues(), getMyInvites().catch(() => [])])
    leagues.value = mine
    invites.value = waiting
    error.value = ''
  } catch (e) {
    // Say whether the API itself is down, so the fix is obvious.
    const apiUp = await getHealth().then(
      () => true,
      () => false,
    )
    error.value = !apiUp
      ? 'API not reachable. Is LeagueApi running on port 5008?'
      : e instanceof ApiError
        ? e.message
        : 'Could not load your leagues.'
  } finally {
    loading.value = false
  }
}

onMounted(load)
// Confirming a result from the bell changes points and clears "Result to confirm".
watch(
  () => notifications.matchesChanged,
  () => load(false),
)
// A league invite answered from the bell: drop the banner and show the new league.
watch(
  () => notifications.invitesChanged,
  () => load(false),
)

// ---- League invites sent straight to you ----
const invites = ref<InviteForMe[]>([])
const inviteNotice = ref<{ text: string; leagueId: number | null } | null>(null)
const inviteError = ref('')
const busyInvite = ref<number | null>(null)
const declining = ref<InviteForMe | null>(null)
const declineConfirm = ref<HTMLButtonElement | null>(null)
let declineReturn: HTMLElement | null = null

function inviteLine(i: InviteForMe) {
  const l = i.league
  const parts = [l.gameSystem, `${l.playerCount} ${l.playerCount === 1 ? 'player' : 'players'}`]
  if (l.currentPhaseNumber && !l.usesPhases) parts.push(`${l.pointsLimit} pts`)
  else if (l.currentPhaseNumber)
    parts.push(`Phase ${l.currentPhaseNumber} of ${l.phaseCount}, ${l.pointsLimit} pts`)
  else if (l.status === 'Draft') parts.push('starting soon')
  const others = active.value.map((a) => a.name)
  const keep =
    others.length === 1
      ? ` ${others[0]} isn't affected.`
      : others.length > 1
        ? " Your other leagues aren't affected."
        : ''
  return `${parts.join(' · ')}. You'd start at ${Math.round(l.startingElo)} Elo.${keep} Expires ${shortDate(i.expiresAt)}.`
}

async function joinInvite(i: InviteForMe) {
  busyInvite.value = i.id
  inviteError.value = ''
  try {
    const joined = await notifications.joinLeague(i.id)
    await auth.reload()
    inviteNotice.value = {
      text: `You've joined ${joined.leagueName}. You start at ${Math.round(i.league.startingElo)} Elo; add a roster to get going.`,
      leagueId: joined.leagueId,
    }
  } catch (e) {
    inviteError.value = e instanceof ApiError ? e.message : 'Could not join the league. Try again.'
    await load(false)
  } finally {
    busyInvite.value = null
  }
}

async function askDecline(i: InviteForMe) {
  declineReturn = document.activeElement as HTMLElement | null
  declining.value = i
  await nextTick()
  declineConfirm.value?.focus()
}

function closeDecline() {
  if (busyInvite.value !== null) return
  declining.value = null
  declineReturn?.focus()
}

async function confirmDecline() {
  const i = declining.value
  if (!i) return
  busyInvite.value = i.id
  inviteError.value = ''
  try {
    await notifications.declineLeague(i.id)
    inviteNotice.value = { text: `You declined the invite to ${i.league.name}.`, leagueId: null }
  } catch (e) {
    inviteError.value =
      e instanceof ApiError ? e.message : 'Could not decline the invite. Try again.'
    await load(false)
  } finally {
    busyInvite.value = null
    declining.value = null
  }
}

const active = computed(() => leagues.value?.active ?? [])
// Site admins manage every league; these are the ones they don't play in.
const managed = computed(() => leagues.value?.managed ?? [])
const managedLine = (l: MyManagedLeague) =>
  l.status === 'Finished' ? `Finished · ${dateRange(l.startDate, l.endDate)}` : phaseLine(l)
const statusPill = (status: MyManagedLeague['status']) =>
  status === 'Draft' ? 'Starting soon' : status === 'Finished' ? 'Finished' : 'Active'
const archived = computed(() => leagues.value?.archived ?? [])

function lpBreakdown(l: MyActiveLeague) {
  const p = l.leaguePoints
  if (!p.fromPainting && !p.fromAdjustments) return 'from matches'
  const parts = [`${p.fromMatches}`]
  if (p.fromPainting) parts.push(`+ ${p.fromPainting} paint`)
  if (p.fromAdjustments)
    parts.push(`${p.fromAdjustments < 0 ? '−' : '+'} ${Math.abs(p.fromAdjustments)}`)
  return parts.join(' ')
}

// A card shows its draw count only when there is one; the archived list shows it for every league if any has one.
const record = (r: MyActiveLeague['record']) => recordText(r)
const archivedDraws = computed(() => anyDraws(archived.value.map((a) => a.record)))

function phaseLine(
  l: Pick<
    MyActiveLeague,
    'phaseNumber' | 'phaseCount' | 'pointsLimit' | 'status' | 'startDate' | 'usesPhases'
  > & { currentRound?: MyActiveLeague['currentRound'] },
) {
  const parts: string[] = []
  // A league without phases has one, which isn't shown: the round and its points limit. Both kinds show the round
  // and its play-by date when there is one.
  if (l.phaseNumber && !l.usesPhases && l.currentRound)
    parts.push(`${roundLine(l.currentRound)} · ${l.pointsLimit} pts`)
  else if (l.phaseNumber && !l.usesPhases) parts.push(`${l.pointsLimit} pts`)
  else if (l.phaseNumber && l.currentRound)
    parts.push(
      `Phase ${l.phaseNumber} of ${l.phaseCount} · ${roundLine(l.currentRound)} · ${l.pointsLimit} pts`,
    )
  else if (l.phaseNumber)
    parts.push(`Phase ${l.phaseNumber} of ${l.phaseCount} · ${l.pointsLimit} pts`)
  else parts.push(l.status === 'Draft' ? 'Not started yet' : 'Between phases')
  if (l.startDate) parts.push(`Started ${dayOnly(l.startDate)}`)
  return parts.join(' · ')
}

const playerLink = (leagueId: number, playerId: number, tab?: string, hash?: string) => ({
  name: 'player',
  params: { leagueId, playerId },
  query: tab ? { tab } : {},
  hash: hash ?? '',
})
</script>

<template>
  <div class="my-leagues">
    <div>
      <h1>My leagues</h1>
      <p class="muted lead">Leagues you play in or manage.</p>
    </div>

    <PageSkeleton v-if="loading" layout="leagues" />
    <div v-else-if="error" class="error-banner" role="alert">{{ error }}</div>

    <template v-else-if="leagues">
      <section
        v-for="i in invites"
        :key="i.id"
        class="invite-banner"
        :aria-labelledby="`invite-title-${i.id}`"
      >
        <div class="invite-text">
          <div class="kicker">League invite</div>
          <h2 :id="`invite-title-${i.id}`">{{ i.invitedBy }} invited you to {{ i.league.name }}</h2>
          <p class="muted">{{ inviteLine(i) }}</p>
        </div>
        <div class="btn-row invite-actions">
          <button
            type="button"
            class="btn btn-primary"
            :disabled="busyInvite === i.id"
            @click="joinInvite(i)"
          >
            {{ busyInvite === i.id ? 'Joining…' : 'Join league' }}
          </button>
          <button type="button" class="btn" :disabled="busyInvite === i.id" @click="askDecline(i)">
            Decline
          </button>
        </div>
      </section>
      <div v-if="inviteError" class="error-banner" role="alert">{{ inviteError }}</div>
      <div v-if="inviteNotice" class="status-box invite-notice" role="status">
        <span>{{ inviteNotice.text }}</span>
        <RouterLink
          v-if="inviteNotice.leagueId"
          :to="{ name: 'players', params: { leagueId: inviteNotice.leagueId } }"
          >See the players</RouterLink
        >
      </div>

      <section aria-labelledby="active-title">
        <div class="section-head">
          <h2 id="active-title">Active leagues</h2>
          <span class="muted">({{ active.length }})</span>
        </div>

        <p v-if="!active.length" class="card muted">
          You're not in an active league yet. Ask a league manager for an invite.
        </p>

        <div class="cards">
          <article v-for="l in active" :key="l.leagueId" class="league-card">
            <div class="card-top">
              <div class="title-block">
                <h3>
                  <RouterLink :to="{ name: 'players', params: { leagueId: l.leagueId } }">{{
                    l.name
                  }}</RouterLink>
                </h3>
                <p class="muted">{{ phaseLine(l) }}</p>
                <PhaseSteps
                  v-if="l.phaseCount && l.usesPhases"
                  class="card-phase"
                  :count="l.phaseCount"
                  :current="l.phaseNumber"
                />
              </div>
              <div class="pills">
                <span class="pill pill-win">{{
                  l.status === 'Draft' ? 'Starting soon' : 'Active'
                }}</span>
                <span v-if="l.role === 'Manager'" class="pill pill-warn">Manager</span>
              </div>
            </div>

            <dl class="stats">
              <div class="stat">
                <dt>Rank</dt>
                <dd class="value">{{ l.rank ? `#${l.rank}` : '—' }}</dd>
                <dd class="sub">of {{ l.playerCount }} players</dd>
              </div>
              <div class="stat">
                <dt><span class="long">League points</span><span class="short">Points</span></dt>
                <dd class="value">{{ l.leaguePoints.total }}</dd>
                <dd class="sub">{{ lpBreakdown(l) }}</dd>
              </div>
              <div class="stat">
                <dt>Record</dt>
                <dd class="value">{{ record(l.record) }}</dd>
                <dd class="sub">{{ recordLabel(l.record.draws > 0) }}</dd>
              </div>
              <div class="stat">
                <dt>Elo</dt>
                <dd class="value">{{ elo(l.elo) }}</dd>
                <dd class="sub">
                  {{ eloChange(l.eloChangeThisPhase) }} {{ l.usesPhases ? 'this phase' : 'so far' }}
                </dd>
              </div>
            </dl>

            <div class="next">
              <span>
                <span class="muted">Next up:</span>{{ ' ' }}
                <strong v-if="l.nextUp">
                  vs {{ l.nextUp.opponentName
                  }}<template v-if="l.nextUp.opponentFaction">
                    ·
                    {{ armyLine(l.nextUp.opponentFaction, l.nextUp.opponentDisposition) }}</template
                  >
                </strong>
                <strong v-else-if="l.nextRoundStartsOn"
                  >Next round starts {{ dayOnly(l.nextRoundStartsOn) }}</strong
                >
                <strong v-else>Not paired yet</strong>
              </span>
              <RouterLink
                v-if="l.resultToConfirm"
                :to="playerLink(l.leagueId, l.playerId, 'matches')"
                class="to-do"
              >
                <span class="dot" aria-hidden="true"></span>Result to confirm
              </RouterLink>
              <!-- The next game is played and entered from your Matches tab. -->
              <RouterLink
                v-else-if="l.nextUp"
                :to="playerLink(l.leagueId, l.playerId, 'matches', '#result')"
                class="enter-result hit"
                >Enter result<span class="visually-hidden">
                  for your game against {{ l.nextUp.opponentName }}</span
                ></RouterLink
              >
            </div>

            <div class="links">
              <RouterLink :to="playerLink(l.leagueId, l.playerId)" class="btn btn-primary"
                >Open my page</RouterLink
              >
              <RouterLink :to="{ name: 'matches', params: { leagueId: l.leagueId } }" class="hit"
                >Matches</RouterLink
              >
              <RouterLink :to="{ name: 'players', params: { leagueId: l.leagueId } }" class="hit"
                >Players</RouterLink
              >
            </div>
          </article>
        </div>
      </section>

      <!-- Site admins only. Starts closed, like Archived: most visits are about the leagues you play in. -->
      <section v-if="managed.length" class="archived" aria-labelledby="managed-title">
        <h2 id="managed-title" class="archived-heading">
          <button
            type="button"
            :aria-expanded="managedOpen"
            aria-controls="managed-list"
            @click="managedOpen = !managedOpen"
          >
            <svg
              viewBox="0 0 16 16"
              aria-hidden="true"
              class="chevron"
              width="16"
              height="16"
              :class="{ open: managedOpen }"
            >
              <path
                d="M6 3l5 5-5 5"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
            <span class="archived-text">
              <span class="archived-title"
                >Leagues you manage <span class="count">({{ managed.length }})</span></span
              >
              <span class="archived-sub"
                >As a site admin you manage every league, including the ones you don't play
                in.</span
              >
            </span>
          </button>
        </h2>
        <div v-if="managedOpen" id="managed-list" class="managed-list">
          <div class="cards">
            <article v-for="l in managed" :key="l.leagueId" class="league-card managed-card">
              <div class="card-top">
                <div class="title-block">
                  <h3>
                    <RouterLink :to="{ name: 'players', params: { leagueId: l.leagueId } }">{{
                      l.name
                    }}</RouterLink>
                  </h3>
                  <p class="muted">{{ managedLine(l) }}</p>
                </div>
                <div class="pills">
                  <span class="pill" :class="l.status === 'Finished' ? 'pill-draw' : 'pill-win'">{{
                    statusPill(l.status)
                  }}</span>
                  <span class="pill pill-warn">Manager</span>
                </div>
              </div>
              <p class="managed-count">
                {{ l.playerCount }} {{ l.playerCount === 1 ? 'player' : 'players' }} · you don't
                play here
              </p>
              <div class="links">
                <RouterLink
                  :to="{ name: 'players', params: { leagueId: l.leagueId } }"
                  class="btn btn-primary"
                  >Players</RouterLink
                >
                <RouterLink :to="{ name: 'matches', params: { leagueId: l.leagueId } }" class="hit"
                  >Matches</RouterLink
                >
                <RouterLink
                  v-if="l.status !== 'Finished'"
                  :to="{ name: 'invites', query: { league: l.leagueId } }"
                  class="hit"
                  >Invites</RouterLink
                >
              </div>
            </article>
          </div>
        </div>
      </section>

      <section v-if="archived.length" class="archived" aria-labelledby="archived-title">
        <h2 id="archived-title" class="archived-heading">
          <button
            type="button"
            :aria-expanded="archivedOpen"
            aria-controls="archived-list"
            @click="archivedOpen = !archivedOpen"
          >
            <svg
              viewBox="0 0 16 16"
              aria-hidden="true"
              class="chevron"
              width="16"
              height="16"
              :class="{ open: archivedOpen }"
            >
              <path
                d="M6 3l5 5-5 5"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
            <span class="archived-text">
              <span class="archived-title"
                >Archived leagues <span class="count">({{ archived.length }})</span></span
              >
              <span class="archived-sub">Finished leagues you played in. Results are final.</span>
            </span>
          </button>
        </h2>

        <div v-if="archivedOpen" id="archived-list">
          <!-- Desktop: table -->
          <div class="table-scroll desktop-table">
            <table class="data-table archived-table">
              <thead>
                <tr>
                  <th>League</th>
                  <th>Dates</th>
                  <th>Final rank</th>
                  <th class="num">Final Elo</th>
                  <th class="num">Record</th>
                  <th>Winner</th>
                  <th><span class="visually-hidden">Open</span></th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="a in archived" :key="a.leagueId">
                  <td>
                    <RouterLink
                      :to="{ name: 'players', params: { leagueId: a.leagueId } }"
                      class="league-name"
                      >{{ a.name }}</RouterLink
                    >
                  </td>
                  <td class="muted">{{ dateRange(a.startDate, a.endDate) }}</td>
                  <td>
                    <strong>{{ a.rank ? `#${a.rank}` : '—' }}</strong>
                    <span class="muted">&nbsp;of {{ a.playerCount }}</span>
                  </td>
                  <td class="num">{{ elo(a.elo) }}</td>
                  <td class="num">{{ recordText(a.record, archivedDraws) }}</td>
                  <td>
                    <span v-if="a.isChampion" class="pill pill-warn">Champion</span>
                    <template v-else>{{ a.winnerName ?? '—' }}</template>
                  </td>
                  <td class="view">
                    <RouterLink :to="playerLink(a.leagueId, a.playerId)">View</RouterLink>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <!-- Phone: stacked list -->
          <ul class="phone-list">
            <li v-for="a in archived" :key="a.leagueId">
              <div class="row-top">
                <RouterLink :to="playerLink(a.leagueId, a.playerId)" class="league-name">{{
                  a.name
                }}</RouterLink>
                <span class="rank"
                  ><strong>{{ a.rank ? `#${a.rank}` : '—' }}</strong>
                  <span class="muted">&nbsp;of {{ a.playerCount }}</span></span
                >
              </div>
              <div class="muted small">{{ dateRange(a.startDate, a.endDate) }}</div>
              <div class="row-meta muted small">
                <span>Elo {{ elo(a.elo) }}</span>
                <span>{{ recordText(a.record, archivedDraws) }}</span>
                <span v-if="a.isChampion" class="pill pill-warn">Champion</span>
                <span v-else-if="a.winnerName">Winner: {{ a.winnerName }}</span>
              </div>
            </li>
          </ul>
        </div>
      </section>
    </template>
    <div
      v-if="declining"
      class="dialog-backdrop"
      @click.self="closeDecline"
      @keydown.esc="closeDecline"
    >
      <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="decline-title">
        <h2 id="decline-title">Decline this invite?</h2>
        <p class="muted dialog-text">
          {{ declining.invitedBy }} will see that you declined. If you change your mind, they can
          send you a new invite.
        </p>
        <div class="btn-row">
          <button type="button" class="btn" :disabled="busyInvite !== null" @click="closeDecline">
            Go back
          </button>
          <button
            ref="declineConfirm"
            type="button"
            class="btn btn-primary"
            :disabled="busyInvite !== null"
            @click="confirmDecline"
          >
            Yes, decline
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.my-leagues {
  display: flex;
  flex-direction: column;
  gap: 1.75rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

.lead {
  margin: 0.25rem 0 0;
}

.invite-banner {
  display: flex;
  align-items: center;
  gap: 1.25rem;
  padding: 1.1rem 1.4rem;
  background: var(--surface);
  border: 1px solid var(--border);
  border-left: 4px solid var(--primary-accent);
  border-radius: 12px;
}

.invite-text {
  flex: 1;
  min-width: 0;
}

.kicker {
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--text-accent);
}

.invite-banner h2 {
  margin: 0.1rem 0 0.25rem;
  font-size: 1.25rem;
  line-height: 1.25;
}

.invite-banner p {
  margin: 0;
  font-size: 0.9rem;
}

.invite-actions {
  flex-shrink: 0;
}

.invite-notice {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem 1rem;
}

.invite-notice a {
  font-weight: 600;
  color: inherit;
}

.dialog-text {
  margin: 0.5rem 0 0;
  font-size: 0.9rem;
}

@media (max-width: 640px) {
  .invite-banner {
    flex-direction: column;
    align-items: stretch;
    gap: 0.75rem;
    padding: 1rem;
  }
}

.section-head {
  display: flex;
  align-items: baseline;
  gap: 0.5rem;
  margin-bottom: 0.75rem;
}

.section-head h2 {
  margin: 0;
  font-size: 1.35rem; /* display font (league.css), which runs narrow */
}

.cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(100%, 30rem), 1fr));
  gap: 1rem;
}

.league-card {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
  min-width: 0;
  padding: 1.1rem 1.25rem;
  background: var(--surface);
  border: 1px solid var(--border);
  border-top: 4px solid var(--primary-accent);
  border-radius: 12px;
}

.card-top {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.4rem 0.75rem;
}

.title-block {
  /* Takes the room the pills leave, so a long line wraps under the name instead of pushing the pills down. */
  flex: 1 1 14rem;
  min-width: 0;
}

h3 {
  margin: 0;
  font-size: 1.25rem;
  line-height: 1.25;
}

h3 a {
  color: var(--text);
  text-decoration: none;
}

h3 a:hover {
  text-decoration: underline;
}

.title-block p {
  margin: 0.1rem 0 0;
  font-size: 0.9rem;
}

.pills {
  display: flex;
  flex: none;
  gap: 0.4rem;
}

.stats {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 0.5rem;
  margin: 0;
}

.stat {
  min-width: 0;
  padding: 0.6rem 0.75rem;
  border-radius: 10px;
  background: var(--bg);
}

.stat dt {
  font-size: 0.7rem;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--text-muted);
  /* One line, as in the mockup: "League points" no longer wraps in a narrow tile. */
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.stat dd {
  margin: 0;
}

.value {
  font-size: 1.65rem;
  font-weight: 700;
  line-height: 1.2;
  font-variant-numeric: tabular-nums;
}

.sub {
  font-size: 0.75rem;
  color: var(--text-muted);
}

.next {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem 0.75rem;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--highlight-bg);
  font-size: 0.9rem;
}

.enter-result {
  font-size: 0.9rem;
  font-weight: 600;
  white-space: nowrap;
}

.next strong {
  font-weight: 600;
}

.to-do {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  font-weight: 600;
  font-size: 0.85rem;
  color: var(--text-attention);
  text-decoration: none;
}

.to-do:hover {
  text-decoration: underline;
}

.dot {
  width: 0.5rem;
  height: 0.5rem;
  border-radius: 50%;
  background: var(--alert-dot);
}

.links {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem 1rem;
}

/* ---- Leagues you manage (site admins) ---- */
.managed-list {
  padding: 0.25rem 1.25rem 1.25rem;
}

.managed-count {
  margin: 0;
  font-size: 0.9rem;
}

/* ---- Archived ---- */
.archived {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 12px;
  overflow: hidden;
}

.archived-heading {
  margin: 0;
  font-size: inherit;
}

.archived-heading button {
  width: 100%;
  display: flex;
  align-items: center;
  gap: 0.75rem;
  min-height: 3.5rem;
  padding: 1rem 1.25rem;
  background: transparent;
  border: none;
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.archived-heading button:hover {
  background: var(--bg);
}

.chevron {
  width: 1rem;
  height: 1rem;
  flex-shrink: 0;
  fill: none;
  stroke: currentColor;
  stroke-width: 2;
  stroke-linecap: round;
  stroke-linejoin: round;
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

.archived-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.card-phase {
  max-width: 10rem;
  margin-top: 0.45rem;
}

.archived-title {
  font-size: 1.35rem; /* same as the other section headings */
  font-weight: 700;
}

.count {
  font-weight: 500;
  color: var(--text-muted);
}

.archived-sub {
  font-family: var(--font-body); /* the h2 around it uses the display font */
  font-size: 0.8rem;
  font-weight: 400; /* not the button's bold */
  letter-spacing: normal;
  color: var(--text-muted);
}

.short {
  display: none;
}

.desktop-table {
  margin: 0;
  padding: 0;
}

.archived-table th,
.archived-table td {
  padding-left: 0.75rem;
  padding-right: 0.75rem;
}

.archived-table th {
  padding-top: 0.6rem;
  border-top: 1px solid var(--border);
}

.archived-table th:first-child,
.archived-table td:first-child {
  padding-left: 1.25rem;
}

.archived-table th:last-child,
.archived-table td:last-child {
  padding-right: 1.25rem;
}

.league-name {
  font-weight: 600;
  color: var(--text);
}

.view {
  text-align: right;
}

.phone-list {
  display: none;
  list-style: none;
  margin: 0;
  padding: 0;
}

.phone-list li {
  padding: 0.75rem 1rem;
  border-top: 1px solid var(--border);
}

.row-top {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 0.5rem;
}

.rank {
  white-space: nowrap;
}

.row-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 0.6rem;
  margin-top: 0.25rem;
}

.small {
  font-size: 0.85rem;
}

@media (max-width: 720px) {
  h1 {
    font-size: var(--page-title-size-phone);
  }

  .my-leagues {
    gap: 1.25rem;
  }

  .league-card {
    padding: 1rem;
  }

  h3 {
    font-size: 1.1rem;
  }

  /* One compact row of four stats, as on the player card, so both leagues fit on about one screen. */
  .stats {
    gap: 0.375rem;
  }

  .stat {
    padding: 0.4rem 0.5rem;
    border-radius: 8px;
  }

  .stat dt {
    font-size: 0.62rem;
    letter-spacing: 0.04em;
  }

  /* As in the phone mockup: rank in a dark tile, points in a tinted one, like the player card. */
  .stat:nth-child(1) {
    background: var(--stat-rank-bg);
    box-shadow: inset 0 0 0 1px var(--stat-rank-border);
  }

  .stat:nth-child(1) dt {
    color: var(--stat-rank-label);
  }

  .stat:nth-child(1) dd {
    color: var(--stat-rank-value);
  }

  .stat:nth-child(2) {
    background: var(--stat-points-bg);
  }

  .stat:nth-child(2) dt,
  .stat:nth-child(2) dd {
    color: var(--stat-points-text);
  }

  .value {
    font-size: 1.35rem;
  }

  .sub,
  .long {
    display: none;
  }

  .short {
    display: inline;
  }

  .archived-heading button {
    padding: 0.875rem 1rem;
  }

  .archived-title {
    font-size: 1.2rem;
  }

  .desktop-table {
    display: none;
  }

  .phone-list {
    display: block;
  }
}
</style>
