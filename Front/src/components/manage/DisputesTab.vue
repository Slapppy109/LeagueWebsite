<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import * as api from '@/api/client'
import PageSkeleton from '@/components/PageSkeleton.vue'
import { dateTime, shortDate } from '@/utils/format'

// Manage page, Disputes tab: every disputed result in the league (top card) and, for the one chosen, the details and
// the ways to settle it (bottom card): keep the entered result, change the score, record a no-show or void the game.
// Settling locks the result and tells both players; a Swiss round waiting for the game is then paired by the server.
const props = defineProps<{ leagueId: number; usesPhases: boolean }>()
const emit = defineEmits<{ notice: [text: string]; count: [open: number] }>()

const disputes = ref<api.ManageDispute[]>([])
const loading = ref(true)
const error = ref('')
const selectedId = ref<number | null>(null)
const remedy = ref<api.DisputeRemedy | null>(null)
const vp1 = ref<number | ''>('')
const vp2 = ref<number | ''>('')
const absent = ref<number | null>(null)
const message = ref('')
const saving = ref(false)
const actionError = ref('')

const errorText = (e: unknown, fallback: string) => (e instanceof api.ApiError && e.message ? e.message : fallback)

async function load() {
  loading.value = true
  error.value = ''
  try {
    disputes.value = await api.getDisputes(props.leagueId)
    emit('count', disputes.value.length)
  } catch (e) {
    error.value = errorText(e, 'Could not load the disputes.')
  } finally {
    loading.value = false
  }
}
onMounted(load)

const selected = computed(
  () => disputes.value.find((d) => d.matchId === selectedId.value) ?? disputes.value[0] ?? null,
)
// A new dispute starts with nothing chosen; the score boxes start from what was entered.
watch(
  () => selected.value?.matchId,
  () => {
    const d = selected.value
    remedy.value = null
    absent.value = null
    message.value = ''
    actionError.value = ''
    vp1.value = d?.resultType === 'Played' ? (d.player1VP ?? '') : ''
    vp2.value = d?.resultType === 'Played' ? (d.player2VP ?? '') : ''
  },
  { immediate: true },
)

const first = (name: string | null) => (name ?? 'someone').split(' ')[0]
const nameOf = (d: api.ManageDispute, id: number | null) => (id === d.player1Id ? d.player1Name : d.player2Name)
const other = (d: api.ManageDispute, id: number | null) => (id === d.player1Id ? d.player2Name : d.player1Name)
const isNoShow = (d: api.ManageDispute) => d.resultType === 'NoShow'
const roundText = (d: api.ManageDispute) =>
  !d.round
    ? 'Round —'
    : props.usesPhases
      ? `Round ${d.round.leagueRound} · phase ${d.round.phaseNumber}, round ${d.round.roundNumber}`
      : `Round ${d.round.leagueRound}`

function summary(d: api.ManageDispute) {
  const by = first(d.enteredByName)
  const disputer = first(d.disputedByName)
  if (isNoShow(d)) return `${by} reported a no-show by ${first(nameOf(d, d.noShowPlayerId))}; ${disputer} disputes it`
  const entered = d.enteredById === d.player2Id ? `${d.player2VP}–${d.player1VP}` : `${d.player1VP}–${d.player2VP}`
  const won = d.winnerId === null ? 'a draw' : `${first(nameOf(d, d.winnerId))} won`
  return `${by} entered ${entered} (${won}); ${disputer} disputes it`
}

const kindNote = (d: api.ManageDispute) =>
  isNoShow(d)
    ? `A no-show report: ${first(d.enteredByName)} says ${first(nameOf(d, d.noShowPlayerId))} didn't turn up.`
    : d.winnerId === null
      ? 'Entered as a draw.'
      : 'A played game, victory points as entered.'

// ---- Settling ----
const REMEDIES: { id: api.DisputeRemedy; label: string }[] = [
  { id: 'Keep', label: 'Keep entered result' },
  { id: 'Change', label: 'Change the score' },
  { id: 'NoShow', label: 'Record a no-show' },
  { id: 'Void', label: 'Void the game' },
]
const vpValid = (v: number | '') => v !== '' && Number.isInteger(v) && v >= 0 && v <= 100
function outcome(d: api.ManageDispute, a: number, b: number) {
  if (a === b) return `A draw, ${a}–${b}`
  return a > b ? `${first(d.player1Name)} wins ${a}–${b}` : `${first(d.player2Name)} wins ${b}–${a}`
}
const remedyText = computed(() => {
  const d = selected.value
  if (!d || !remedy.value) return ''
  switch (remedy.value) {
    case 'Keep':
      return isNoShow(d)
        ? `Confirms ${first(d.enteredByName)}'s no-show report: ${first(other(d, d.noShowPlayerId))} wins by default. No Elo, as for every no-show.`
        : `Confirms the result as ${first(d.enteredByName)} entered it: ${outcome(d, d.player1VP ?? 0, d.player2VP ?? 0)}. League points and Elo apply.`
    case 'Change':
      return vpValid(vp1.value) && vpValid(vp2.value)
        ? `Records ${first(d.player1Name)} ${vp1.value} – ${vp2.value} ${first(d.player2Name)}: ${outcome(d, vp1.value as number, vp2.value as number)}. League points and Elo are worked out from this score.`
        : 'Enter both scores, 0 to 100.'
    case 'NoShow':
      return absent.value === null
        ? "Choose the player who didn't turn up."
        : `${other(d, absent.value)} wins by default; ${first(nameOf(d, absent.value))} gets nothing. No Elo.`
    case 'Void':
      return 'Cancels the game as not played: no league points and no Elo for either player. It still counts as their game for the round (not a bye).'
  }
  return ''
})
const canSettle = computed(() => {
  if (!selected.value || !remedy.value || saving.value) return false
  if (message.value.trim().length > api.SETTLE_MESSAGE_MAX) return false
  if (remedy.value === 'Change') return vpValid(vp1.value) && vpValid(vp2.value)
  if (remedy.value === 'NoShow') return absent.value !== null
  return true
})

async function settle() {
  const d = selected.value
  if (!d || !remedy.value || !canSettle.value) return
  saving.value = true
  actionError.value = ''
  const settled = remedy.value
  const note = message.value.trim()
  try {
    const left = await api.settleDispute(props.leagueId, d.matchId, {
      remedy: settled,
      player1VP: settled === 'Change' ? (vp1.value as number) : undefined,
      player2VP: settled === 'Change' ? (vp2.value as number) : undefined,
      absentPlayerId: settled === 'NoShow' ? (absent.value ?? undefined) : undefined,
      message: note || undefined,
    })
    const what =
      settled === 'Keep'
        ? 'the entered result stands'
        : settled === 'Change'
          ? `the result is now ${first(d.player1Name)} ${vp1.value} – ${vp2.value} ${first(d.player2Name)}`
          : settled === 'NoShow'
            ? `no-show recorded for ${nameOf(d, absent.value)}`
            : `${d.player1Name} v ${d.player2Name} was voided`
    disputes.value = left
    selectedId.value = null
    emit('count', left.length)
    emit(
      'notice',
      `Dispute settled: ${what}. Both players were told${note ? ', with your message' : ''}. ` +
        (left.length ? `${left.length} ${left.length === 1 ? 'dispute is' : 'disputes are'} left.` : 'No disputes left.'),
    )
  } catch (e) {
    actionError.value = errorText(e, 'Could not settle the dispute.')
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <PageSkeleton v-if="loading && !disputes.length" layout="rows" :count="3" />
  <div v-else-if="error" class="error-banner" role="alert">
    {{ error }} <button type="button" class="link-button" @click="load">Retry</button>
  </div>

  <template v-else>
    <section class="card list" aria-labelledby="disputes-title">
      <div class="card-head">
        <div>
          <h2 id="disputes-title">Disputes</h2>
          <p class="muted sub">Results a player has disputed. Choose one to see the details and settle it.</p>
        </div>
        <span v-if="disputes.length" class="pill pill-warn">
          {{ disputes.length }} open {{ disputes.length === 1 ? 'dispute' : 'disputes' }}
        </span>
      </div>
      <p v-if="!disputes.length" class="muted empty">No disputes right now. Every result is settled.</p>
      <ul v-else class="rows" aria-label="Disputed games">
        <li v-for="d in disputes" :key="d.matchId">
          <button
            type="button"
            class="row"
            :class="{ on: selected?.matchId === d.matchId }"
            :aria-pressed="selected?.matchId === d.matchId"
            @click="selectedId = d.matchId"
          >
            <span class="row-main">
              <span class="kicker">{{ roundText(d) }}</span>
              <strong>{{ d.player1Name }} v {{ d.player2Name }}</strong>
              <span class="muted small">{{ summary(d) }}</span>
            </span>
            <span class="row-pills">
              <span v-if="d.holdsUpSwiss" class="pill pill-warn">Holds up Swiss</span>
              <span v-if="d.disputedAt" class="pill pill-draw">Disputed {{ shortDate(d.disputedAt) }}</span>
            </span>
          </button>
        </li>
      </ul>
    </section>

    <section v-if="selected" class="card viewer" aria-labelledby="dispute-title">
      <div>
        <span class="kicker">
          {{ roundText(selected) }}<template v-if="selected.round?.playBy"> · play by {{ shortDate(selected.round.playBy) }}</template>
        </span>
        <h2 id="dispute-title">{{ selected.player1Name }} v {{ selected.player2Name }}</h2>
      </div>
      <p v-if="selected.holdsUpSwiss" class="status-box holds">
        The next Swiss round waits for this game: it's paired once every game of this round is confirmed. The round's
        deadline doesn't close a disputed game.
      </p>

      <div>
        <h3 class="kicker">What was entered</h3>
        <div class="scoreline">
          <span>
            <strong>{{ selected.player1Name }}</strong>
            <span v-if="selected.winnerId === selected.player1Id" class="pill pill-win">Winner</span>
          </span>
          <span class="score display">{{ selected.player1VP ?? 0 }} – {{ selected.player2VP ?? 0 }}</span>
          <span class="right">
            <strong>{{ selected.player2Name }}</strong>
            <span v-if="selected.winnerId === selected.player2Id" class="pill pill-win">Winner</span>
          </span>
        </div>
        <p class="hint">{{ kindNote(selected) }}</p>
      </div>

      <dl class="details">
        <dt>Entered by</dt>
        <dd>{{ selected.enteredByName ?? '—' }}<template v-if="selected.enteredAt"> · {{ dateTime(selected.enteredAt) }}</template></dd>
        <dt>Disputed by</dt>
        <dd>{{ selected.disputedByName ?? '—' }}<template v-if="selected.disputedAt"> · {{ dateTime(selected.disputedAt) }}</template></dd>
        <dt>Their reason</dt>
        <dd>
          <blockquote v-if="selected.reason">{{ selected.reason }}</blockquote>
          <span v-else class="muted">No reason given.</span>
        </dd>
        <dt>Mission</dt>
        <dd>{{ selected.mission ?? '—' }}</dd>
        <dt>Battle report</dt>
        <dd>
          <a v-if="selected.battleReportUrl" :href="selected.battleReportUrl" target="_blank" rel="noopener noreferrer">Open the battle report</a>
          <span v-else>None</span>
        </dd>
      </dl>

      <fieldset class="settle">
        <legend>Settle it</legend>
        <div class="segmented remedies" role="group" aria-label="How to settle the dispute">
          <button
            v-for="r in REMEDIES"
            :key="r.id"
            type="button"
            :aria-pressed="remedy === r.id"
            :disabled="saving"
            @click="remedy = r.id"
          >
            {{ r.label }}
          </button>
        </div>

        <div v-if="remedy === 'Change'" class="vp-row">
          <div class="form-field">
            <label for="vp-1">{{ selected.player1Name }}</label>
            <input id="vp-1" v-model.number="vp1" type="number" min="0" max="100" step="1" inputmode="numeric" />
          </div>
          <div class="form-field">
            <label for="vp-2">{{ selected.player2Name }}</label>
            <input id="vp-2" v-model.number="vp2" type="number" min="0" max="100" step="1" inputmode="numeric" />
          </div>
          <span class="hint">Victory points, 0 to 100</span>
        </div>

        <div v-if="remedy === 'NoShow'">
          <span id="absent-label" class="field-label">Who didn't show up?</span>
          <span class="segmented" role="group" aria-labelledby="absent-label">
            <button
              v-for="id in [selected.player1Id, selected.player2Id]"
              :key="id"
              type="button"
              :aria-pressed="absent === id"
              @click="absent = id"
            >
              {{ nameOf(selected, id) }}
            </button>
          </span>
        </div>

        <p v-if="remedy" class="effect" aria-live="polite">{{ remedyText }}</p>

        <div class="form-field">
          <label for="settle-message">
            Message to both players <span class="muted optional">(optional, shown in their bell)</span>
          </label>
          <textarea
            id="settle-message"
            v-model="message"
            rows="2"
            :maxlength="api.SETTLE_MESSAGE_MAX"
            placeholder="e.g. Checked the photos: you stopped after turn 4."
            aria-describedby="settle-count"
          ></textarea>
          <span id="settle-count" class="hint">{{ message.length }} / {{ api.SETTLE_MESSAGE_MAX }}</span>
        </div>

        <div class="footer">
          <span class="hint">Both players get a bell notification. The result is then locked like any confirmed result.</span>
          <button type="button" class="btn btn-primary" :disabled="!canSettle" @click="settle">
            {{ saving ? 'Settling…' : 'Settle dispute' }}
          </button>
        </div>
        <p v-if="actionError" class="form-error" role="alert">{{ actionError }}</p>
      </fieldset>
    </section>
  </template>
</template>

<style scoped>
.sub {
  margin: 0.2rem 0 0;
  font-size: 0.9rem;
}

.small {
  font-size: 0.85rem;
}

.kicker {
  display: block;
  margin: 0;
  font-size: 0.75rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
}

.list {
  padding-bottom: 0;
}

.empty {
  margin: 0 0 1.25rem;
}

.rows {
  margin: 0 -1.25rem;
  padding: 0;
  list-style: none;
  border-top: 1px solid var(--border);
}

.rows li {
  border-bottom: 1px solid var(--border);
}

.rows li:last-child {
  border-bottom: none;
}

.row {
  width: 100%;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem 1rem;
  padding: 0.75rem 1.25rem;
  border: none;
  border-left: 4px solid transparent;
  background: transparent;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.row:hover {
  background: var(--surface-sunken);
}

.row.on {
  background: var(--highlight-bg);
  border-left-color: var(--primary);
}

.row-main {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.row-pills {
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
}

.viewer {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.viewer h2 {
  margin: 0.15rem 0 0;
}

.holds {
  margin: 0;
}

.scoreline {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  align-items: center;
  gap: 0.5rem;
  margin-top: 0.4rem;
  padding: 0.75rem;
  border: 1px solid var(--border);
  border-radius: 10px;
}

.scoreline > span {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.2rem;
  min-width: 0;
}

.scoreline .right {
  align-items: flex-end;
  text-align: right;
}

.score {
  font-family: var(--font-display);
  font-size: 1.9rem;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.scoreline + .hint {
  margin: 0.4rem 0 0;
}

.details {
  display: grid;
  grid-template-columns: 10rem minmax(0, 1fr);
  gap: 0.5rem 1rem;
  margin: 0;
  font-size: 0.95rem;
}

.details dt {
  color: var(--text-muted);
}

.details dd {
  margin: 0;
  overflow-wrap: anywhere;
}

blockquote {
  margin: 0;
  padding: 0.5rem 0.75rem;
  border-left: 3px solid var(--border-strong);
  border-radius: 0 8px 8px 0;
  background: var(--surface-sunken);
}

.settle {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  margin: 0;
  padding: 0.9rem 0 0;
  border: none;
  border-top: 1px solid var(--border);
  min-width: 0;
}

.settle legend {
  float: left;
  width: 100%;
  padding: 0;
  margin-bottom: 0.25rem;
  font-size: 1.05rem;
  font-weight: 700;
}

.field-label {
  display: block;
  margin-bottom: 0.3rem;
  font-weight: 600;
  font-size: 0.85rem;
}

.vp-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.75rem 1rem;
}

.vp-row .form-field {
  width: 9.5rem;
  margin: 0;
}

.vp-row input {
  font-variant-numeric: tabular-nums;
}

.vp-row .hint {
  margin-bottom: 0.7rem;
}

.effect {
  margin: 0;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--surface-sunken);
}

.settle .form-field {
  margin: 0;
}

.settle textarea {
  width: 100%;
  box-sizing: border-box;
  padding: 0.5rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  font: inherit;
  resize: vertical;
}

.optional {
  font-weight: 400;
}

.footer {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.6rem 1rem;
}

.footer .hint {
  flex: 1 1 16rem;
  margin: 0;
}

@media (max-width: 720px) {
  .remedies {
    display: grid;
    grid-template-columns: 1fr 1fr;
  }

  .details {
    grid-template-columns: minmax(0, 1fr);
    gap: 0.1rem;
  }

  .details dd {
    margin-bottom: 0.5rem;
  }

  .footer .btn {
    width: 100%;
  }
}
</style>
