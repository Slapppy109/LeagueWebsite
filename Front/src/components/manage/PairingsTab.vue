<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import * as api from '@/api/client'
import PageSkeleton from '@/components/PageSkeleton.vue'
import { useAuthStore } from '@/stores/auth'
import { dayOnly, deadline, shortDate } from '@/utils/format'

// Manage page, Pairings tab. Pairing happens by itself on the server, following the league's plan: round robin until
// the league's Swiss-from limit (drawn ahead, shown here as Future pairings), then Swiss, paired once every game of
// the round before has a confirmed result. A manager can move where Swiss starts and record no-shows for games
// holding a Swiss round up. Round numbers count through the whole league (round 8 of 16).
const props = defineProps<{ leagueId: number }>()
const emit = defineEmits<{ notice: [text: string] }>()
const auth = useAuthStore()

const plan = ref<api.PairingPlan | null>(null)
const loading = ref(true)
const error = ref('')
const editing = ref(false)
const pendingStart = ref(0)
const saving = ref(false)
const actionError = ref('')
/** The open game whose no-show is being recorded, and who didn't turn up. */
const picking = ref<number | null>(null)
const absent = ref<number | null>(null)

const message = (e: unknown, fallback: string) => (e instanceof api.ApiError && e.message ? e.message : fallback)

async function load() {
  loading.value = true
  error.value = ''
  try {
    plan.value = await api.getPairings(props.leagueId)
  } catch (e) {
    error.value = message(e, 'Could not load the pairings.')
  } finally {
    loading.value = false
  }
}
onMounted(load)

const rounds = computed(() => plan.value?.rounds ?? [])
const total = computed(() => rounds.value.length)
const slot = (n: number | null) => (n === null ? null : (rounds.value.find((r) => r.leagueRound === n) ?? null))
const phases = computed(() => plan.value?.usesPhases ?? true)
const inPhase = (s: api.PairingSlot) => `phase ${s.phaseNumber}, round ${s.roundNumber}`
const dates = (s: api.PairingSlot) =>
  s.startsOn && s.playBy ? `${dayOnly(s.startsOn)} – ${shortDate(s.playBy)}` : s.playBy ? `play by ${shortDate(s.playBy)}` : ''
function phaseSpan(a: number, b: number) {
  const pa = slot(a)?.phaseNumber
  const pb = slot(b)?.phaseNumber
  return pa === pb ? `phase ${pa}` : `phases ${pa}–${pb}`
}

const swissStart = computed(() => plan.value?.swissStartRound ?? 1)
const next = computed(() => slot(plan.value?.nextRound ?? null))
const roundRobinNow = computed(() => !!next.value && next.value.leagueRound < swissStart.value)
const hasSwiss = computed(() => swissStart.value <= total.value)

const source = computed(() => {
  const p = plan.value!
  if (!p.usesPhases) return 'No phases: Swiss every round'
  if (p.changed) return `Changed for this league: Swiss from round ${p.swissStartRound}`
  return `League setting: Swiss from ${p.swissFromPoints} points`
})

const segments = computed(() => {
  const out: { label: string; sub: string; grow: number; now: boolean; mark: string }[] = []
  const nextNo = next.value?.leagueRound ?? total.value + 1
  if (phases.value && swissStart.value > 1) {
    const last = Math.min(swissStart.value - 1, total.value)
    out.push({
      label: 'Round robin',
      sub: `Rounds 1–${last} · ${phaseSpan(1, last)}`,
      grow: last,
      now: roundRobinNow.value,
      mark: roundRobinNow.value ? `Now: round ${nextNo}` : 'Done',
    })
  }
  if (hasSwiss.value) {
    out.push({
      label: 'Swiss',
      sub: `Rounds ${swissStart.value}–${total.value}${phases.value ? ` · ${phaseSpan(swissStart.value, total.value)}` : ''}`,
      grow: total.value - swissStart.value + 1,
      now: !roundRobinNow.value && !!next.value,
      mark: !roundRobinNow.value && next.value ? `Now: round ${nextNo}` : '',
    })
  }
  return out
})

const waitingOn = computed(() => slot(plan.value?.waitingOnRound ?? null))
const nextSwiss = computed(() => plan.value?.nextSwissRound ?? null)
const openGamesShown = computed(() => !!waitingOn.value && (plan.value?.openGames.length ?? 0) > 0)
const nextLine = computed(() => {
  if (roundRobinNow.value)
    return hasSwiss.value
      ? `Round robin to round ${swissStart.value - 1}, then Swiss from round ${swissStart.value}`
      : 'Round robin to the end of the league'
  if (nextSwiss.value === null) return hasSwiss.value ? 'Every Swiss round has been paired.' : 'Every round has been paired.'
  const before = waitingOn.value?.leagueRound ?? nextSwiss.value - 1
  return `Swiss: round ${nextSwiss.value} is paired as soon as every round ${before} game has a confirmed result`
})
const nextNote = computed(() => {
  const p = plan.value!
  if (roundRobinNow.value || nextSwiss.value === null) return ''
  const done = waitingOn.value ? `${p.waitingOnGames - p.openGames.length} of ${p.waitingOnGames} done so far. ` : ''
  const first = nextSwiss.value === swissStart.value
  return (
    done +
    (first
      ? 'The first Swiss round: everyone starts on 0 Swiss wins, so it is paired by Elo.'
      : phases.value
        ? `By Swiss wins from round ${swissStart.value} on, then Elo. Round-robin results, meetings and byes don't count.`
        : 'By wins, then Elo.')
  )
})

// ---- Change plan ----
const options = computed(() => {
  const p = plan.value!
  const from = p.nextRound ?? total.value
  return rounds.value
    .filter((r) => r.leagueRound >= from)
    .map((r) => ({
      value: r.leagueRound,
      label: `Round ${r.leagueRound} · ${inPhase(r)}${r.leagueRound === p.defaultSwissStartRound ? ' (league setting)' : r.leagueRound === from ? ' (now)' : ''}`,
    }))
})
function openPlan() {
  editing.value = !editing.value
  pendingStart.value = swissStart.value
  actionError.value = ''
}
async function savePlan() {
  const p = plan.value!
  saving.value = true
  actionError.value = ''
  try {
    const back = pendingStart.value === p.defaultSwissStartRound
    plan.value = await api.setPairingPlan(props.leagueId, back ? null : pendingStart.value)
    editing.value = false
    emit(
      'notice',
      back
        ? `Plan back to the league setting: Swiss from round ${pendingStart.value}.`
        : `Plan changed: Swiss from round ${pendingStart.value}. Future pairings are updated.`,
    )
  } catch (e) {
    actionError.value = message(e, 'Could not change the plan.')
  } finally {
    saving.value = false
  }
}

// ---- Open games and no-shows ----
const players = computed(() => new Map((plan.value?.players ?? []).map((p) => [p.playerId, p])))
const name = (id: number) => players.value.get(id)?.displayName ?? 'Deleted player'
const first = (id: number) => name(id).split(' ')[0]
const stateText = (g: api.PairingOpenGame) =>
  g.state === 'Entered' ? 'Waiting to be confirmed' : g.state === 'Disputed' ? 'Disputed: a manager needs to settle it' : 'Not played yet'
const statePill = (g: api.PairingOpenGame) =>
  g.state === 'Entered' ? 'pill-warn' : g.state === 'Disputed' ? 'pill-loss' : 'pill-draw'
function pick(g: api.PairingOpenGame) {
  picking.value = picking.value === g.matchId ? null : g.matchId
  absent.value = null
  actionError.value = ''
}
async function saveNoShow(g: api.PairingOpenGame) {
  if (absent.value === null) return
  const gone = absent.value
  saving.value = true
  actionError.value = ''
  try {
    const before = plan.value!.openGames.length
    plan.value = await api.recordNoShow(props.leagueId, g.matchId, gone)
    picking.value = null
    const left = plan.value.waitingOnRound === null ? 0 : plan.value.openGames.length
    const round = waitingOn.value?.leagueRound
    emit(
      'notice',
      `No-show recorded for ${name(gone)}. ` +
        (left && left < before
          ? `${left} round ${round} ${left === 1 ? 'game is' : 'games are'} still open.`
          : 'The round is complete, so the next Swiss round has been paired.'),
    )
  } catch (e) {
    actionError.value = message(e, 'Could not record the no-show.')
  } finally {
    saving.value = false
  }
}

// ---- Future pairings (round robin drawn ahead) ----
const future = computed(() => plan.value?.futureRounds ?? [])
const futureSpan = computed(() => {
  const f = future.value
  if (!f.length) return ''
  const a = f[0]!.slot.leagueRound
  const b = f[f.length - 1]!.slot.leagueRound
  return a === b ? `round ${a}` : `rounds ${a}–${b}`
})
const line = (id: number) => {
  const p = players.value.get(id)
  return p ? `#${p.rank} · ${p.leaguePoints} pts` : ''
}
const isMine = (g: { player1Id: number; player2Id: number }) =>
  g.player1Id === auth.user?.playerId || g.player2Id === auth.user?.playerId
</script>

<template>
  <PageSkeleton v-if="loading && !plan" layout="rows" :count="4" />
  <div v-else-if="error" class="error-banner" role="alert">
    {{ error }} <button type="button" class="link-button" @click="load">Retry</button>
  </div>

  <template v-else-if="plan">
    <section class="card plan" aria-labelledby="pair-title">
      <div>
        <h2 id="pair-title">
          <template v-if="next">Next round · Round {{ next.leagueRound }} of {{ total }}</template>
          <template v-else>Every round has started</template>
        </h2>
        <p v-if="next" class="muted sub">
          <template v-if="phases">{{ inPhase(next).replace(/^p/, 'P') }} · </template>{{ dates(next) }}
        </p>
      </div>

      <div v-if="total">
        <div class="plan-head">
          <h3 id="plan-label" class="kicker">Pairing plan</h3>
          <span class="muted small">{{ source }}</span>
        </div>
        <ol class="segments" aria-labelledby="plan-label">
          <li v-for="s in segments" :key="s.label" :class="{ now: s.now }" :style="{ flexGrow: s.grow }">
            <strong>{{ s.label }}</strong>
            <span class="muted small">{{ s.sub }}</span>
            <span v-if="s.mark" class="pill" :class="s.now ? 'pill-warn' : 'pill-draw'">{{ s.mark }}</span>
          </li>
        </ol>
      </div>
      <p v-else class="muted">This league has no rounds yet.</p>

      <div class="next-line">
        <p>
          <strong>{{ nextLine }}</strong>
          <span v-if="nextNote" class="muted small note">{{ nextNote }}</span>
        </p>
        <button v-if="plan.canChangePlan" type="button" class="link-button" :aria-expanded="editing" @click="openPlan">
          Change plan
        </button>
      </div>

      <div v-if="openGamesShown" class="open-games">
        <h3 class="kicker">Round {{ waitingOn?.leagueRound }} games still open</h3>
        <ul>
          <li v-for="g in plan.openGames" :key="g.matchId">
            <div class="open-row">
              <span><strong>{{ name(g.player1Id) }}</strong> <span class="muted">v</span> <strong>{{ name(g.player2Id) }}</strong></span>
              <span class="open-actions">
                <span class="pill" :class="statePill(g)">{{ stateText(g) }}</span>
                <button
                  v-if="g.state === 'NotPlayed'"
                  type="button"
                  class="btn small-btn"
                  :aria-expanded="picking === g.matchId"
                  @click="pick(g)"
                >
                  Record no-show
                </button>
              </span>
            </div>
            <div v-if="picking === g.matchId" class="no-show">
              <div>
                <span :id="`ns-${g.matchId}`" class="field-label">Who didn't show up?</span>
                <span class="segmented" role="group" :aria-labelledby="`ns-${g.matchId}`">
                  <button
                    v-for="id in [g.player1Id, g.player2Id]"
                    :key="id"
                    type="button"
                    :aria-pressed="absent === id"
                    @click="absent = id"
                  >
                    {{ name(id) }}
                  </button>
                </span>
              </div>
              <div class="buttons">
                <button type="button" class="btn" :disabled="saving" @click="pick(g)">Cancel</button>
                <button type="button" class="btn btn-primary" :disabled="absent === null || saving" @click="saveNoShow(g)">
                  {{ saving ? 'Saving…' : 'Save no-show' }}
                </button>
              </div>
              <p class="hint">
                <template v-if="absent !== null">
                  {{ name(absent === g.player1Id ? g.player2Id : g.player1Id) }} wins by default. Both players get a bell
                  notification; the game counts as played.
                </template>
                <template v-else>Choose the player who didn't turn up, {{ first(g.player1Id) }} or {{ first(g.player2Id) }}.</template>
              </p>
            </div>
          </li>
        </ul>
        <p v-if="waitingOn?.playBy" class="hint">
          Anything still open closes by itself at the end of round {{ waitingOn.leagueRound }} ({{ deadline(waitingOn.playBy) }}): an
          entered result is kept as entered, and a game nobody entered is closed as not played (no points, no Elo, no
          Swiss win). Disputed games wait for a manager.
        </p>
      </div>

      <div v-if="editing" class="edit-plan">
        <div class="edit-row">
          <div class="form-field">
            <label for="swiss-start">Swiss starts</label>
            <select id="swiss-start" v-model.number="pendingStart" :disabled="saving">
              <option v-for="o in options" :key="o.value" :value="o.value">{{ o.label }}</option>
            </select>
          </div>
          <div class="buttons">
            <button type="button" class="btn" :disabled="saving" @click="editing = false">Cancel</button>
            <button type="button" class="btn btn-primary" :disabled="saving" @click="savePlan">
              {{ saving ? 'Saving…' : 'Save plan' }}
            </button>
          </div>
        </div>
        <p class="hint">
          Only rounds that haven't started can change. The league setting is Swiss from {{ plan.swissFromPoints }} points; choose it
          again to go back to it.
        </p>
      </div>
      <p v-if="actionError" class="form-error" role="alert">{{ actionError }}</p>
    </section>

    <section v-if="future.length" class="card future" aria-labelledby="future-title">
      <div class="future-head">
        <h3 id="future-title">Future pairings</h3>
        <p class="muted sub">
          Round robin, {{ futureSpan }}. Each round goes out by itself when it starts: players see their game on Matches and
          get a bell notification.
        </p>
      </div>
      <div v-for="r in future" :key="r.slot.leagueRound" class="round">
        <div class="round-head">
          <h4>
            Round {{ r.slot.leagueRound }}
            <span class="muted">· <template v-if="phases">{{ inPhase(r.slot) }} · </template>{{ dates(r.slot) }}</span>
          </h4>
          <span v-if="r.slot.startsOn" class="pill pill-draw">Goes out {{ dayOnly(r.slot.startsOn) }}</span>
        </div>
        <ul class="games">
          <li v-for="(g, i) in r.games" :key="i" :class="{ mine: isMine(g) }">
            <span class="game-no">Game {{ i + 1 }}</span>
            <span class="side"><strong>{{ name(g.player1Id) }}</strong> <span class="muted">{{ line(g.player1Id) }}</span></span>
            <span class="vs muted">vs</span>
            <span class="side"><strong>{{ name(g.player2Id) }}</strong> <span class="muted">{{ line(g.player2Id) }}</span></span>
          </li>
          <li v-if="r.byePlayerId" class="bye">
            <span class="pill pill-draw">Bye</span>
            <span><strong>{{ name(r.byePlayerId) }}</strong> <span class="muted">{{ line(r.byePlayerId) }}</span></span>
          </li>
        </ul>
      </div>
      <p v-if="hasSwiss" class="hint foot">
        Then Swiss: rounds {{ swissStart }}–{{ total }}. Each is paired once every game of the round before has a confirmed
        result, by Swiss wins, then Elo. Round-robin results, meetings and byes don't count.
      </p>
    </section>
  </template>
</template>

<style scoped>
.plan {
  display: flex;
  flex-direction: column;
  gap: 0.9rem;
}

.plan h2 {
  margin: 0;
}

.sub {
  margin: 0.2rem 0 0;
  font-size: 0.9rem;
}

.small {
  font-size: 0.85rem;
}

.kicker {
  margin: 0;
  font-size: 0.75rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
}

.plan-head {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  justify-content: space-between;
  gap: 0.25rem 0.75rem;
  margin-bottom: 0.4rem;
}

.segments {
  display: flex;
  gap: 0.4rem;
  margin: 0;
  padding: 0;
  list-style: none;
}

.segments li {
  flex: 1 1 0;
  min-width: 0;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.15rem;
  padding: 0.6rem 0.75rem;
  border: 1px solid var(--border);
  border-radius: 8px;
}

.segments li.now {
  background: var(--highlight-bg);
  border-color: var(--border-strong);
}

.segments .pill {
  margin-top: 0.3rem;
}

.next-line {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  justify-content: space-between;
  gap: 0.4rem 1rem;
  padding-top: 0.75rem;
  border-top: 1px solid var(--border);
}

.next-line p {
  flex: 1 1 18rem;
  margin: 0;
}

.note {
  display: block;
  margin-top: 0.15rem;
}

.open-games ul {
  margin: 0.4rem 0 0;
  padding: 0;
  list-style: none;
  border: 1px solid var(--border);
  border-radius: 8px;
}

.open-games li {
  padding: 0.6rem 0.75rem;
}

.open-games li + li {
  border-top: 1px solid var(--border);
}

.open-row,
.open-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.4rem 0.75rem;
}

.open-row {
  justify-content: space-between;
}

.small-btn {
  min-height: 2.25rem;
  padding: 0.3rem 0.75rem;
}

.no-show {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.6rem 1rem;
  margin-top: 0.6rem;
}

.no-show .hint {
  flex: 1 1 100%;
  margin: 0;
}

.field-label {
  display: block;
  margin-bottom: 0.3rem;
  font-weight: 600;
  font-size: 0.85rem;
}

.buttons {
  display: flex;
  gap: 0.5rem;
}

.open-games > .hint {
  margin: 0.4rem 0 0;
}

.edit-plan {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  padding: 0.9rem;
  background: var(--surface-sunken);
  border: 1px solid var(--border);
  border-radius: 10px;
}

.edit-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.6rem 1rem;
}

.edit-row .form-field {
  flex: 0 1 25rem;
  margin: 0;
}

.edit-row select {
  width: 100%;
  min-height: 2.75rem;
  padding: 0.4rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  font: inherit;
}

.edit-plan .hint {
  margin: 0;
}

.future {
  padding-bottom: 0;
}

.future-head h3 {
  margin: 0;
  font-size: 1.1rem;
}

.future-head {
  margin-bottom: 0.75rem;
}

.round {
  margin: 0 -1.25rem;
}

.round-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem 0.75rem;
  padding: 0.6rem 1.25rem;
  background: var(--surface-sunken);
  border-top: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
}

.round-head h4 {
  margin: 0;
  font-size: 0.95rem;
}

.round-head h4 .muted {
  font-weight: 400;
}

.games {
  list-style: none;
  margin: 0;
  padding: 0;
}

.games li {
  display: grid;
  grid-template-columns: 4.5rem minmax(0, 1fr) 2rem minmax(0, 1fr);
  align-items: baseline;
  gap: 0.25rem 0.75rem;
  padding: 0.7rem 1.25rem;
  border-bottom: 1px solid var(--border);
  font-size: 0.95rem;
}

.games li:last-child {
  border-bottom: none;
}

.games li.mine {
  background: var(--highlight-bg);
}

.game-no {
  color: var(--text-muted);
  font-size: 0.85rem;
  white-space: nowrap;
}

.side {
  overflow-wrap: anywhere;
}

.side .muted {
  font-size: 0.85rem;
  white-space: nowrap;
}

.games li.bye {
  display: flex;
  gap: 0.6rem;
  align-items: center;
}

.foot {
  margin: 0 -1.25rem;
  padding: 0.75rem 1.25rem;
  border-top: 1px solid var(--border);
}

@media (max-width: 720px) {
  .segments {
    flex-direction: column;
  }

  .no-show,
  .no-show .segmented {
    width: 100%;
  }

  .no-show .segmented {
    display: grid;
    grid-template-columns: 1fr 1fr;
  }

  .buttons {
    width: 100%;
  }

  .buttons .btn {
    flex: 1;
  }

  .games li {
    grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  }

  .game-no {
    grid-column: 1 / -1;
  }

  .games li .side:last-child {
    text-align: right;
  }

  .side .muted {
    display: block;
  }
}
</style>
