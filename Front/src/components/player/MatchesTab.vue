<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import {
  ApiError,
  reportNoShow,
  submitResult,
  type LeagueDetail,
  type PlayerMatches,
} from '@/api/client'
import { possessive, shortDate, signed } from '@/utils/format'
import { rowLabel } from './results'

// "Next up" game (owner enters the result there) and the match history grouped by phase.
const props = defineProps<{ league: LeagueDetail; matches: PlayerMatches; isMe: boolean }>()
const emit = defineEmits<{ changed: [] }>()

const next = computed(() => props.matches.nextUp)
const nextPhase = computed(() => props.league.phases.find((p) => p.id === next.value?.phaseId))

// Number inputs: Vue's v-model hands back a number (or '' when empty), so accept both.
const vpFor = ref<string | number>('')
const vpAgainst = ref<string | number>('')
const reportLink = ref('')
const formError = ref('')
const submitted = ref<{ title: string; text: string } | null>(null)
const dialog = ref<'result' | 'noshow' | null>(null)
const busy = ref(false)
const dialogFirstButton = ref<HTMLButtonElement | null>(null)

// A different next game (after a submit, or another player's page) starts a clean form.
watch(
  () => next.value?.matchId,
  () => {
    vpFor.value = ''
    vpAgainst.value = ''
    reportLink.value = ''
    formError.value = ''
  },
)

function parseVp(value: string | number): number | null {
  if (String(value).trim() === '') return null
  const n = Number(value)
  return Number.isInteger(n) && n >= 0 && n <= 100 ? n : NaN
}

const scores = computed(() => ({ a: parseVp(vpFor.value), b: parseVp(vpAgainst.value) }))
const outcome = computed(() => {
  const { a, b } = scores.value
  if (a === null || b === null || Number.isNaN(a) || Number.isNaN(b)) return null
  const result = a > b ? 'Win' : a < b ? 'Loss' : 'Draw'
  const phase = nextPhase.value
  const lp = !phase
    ? null
    : result === 'Win'
      ? phase.winPoints
      : result === 'Loss'
        ? phase.lossPoints
        : phase.drawPoints
  return {
    result,
    lp,
    text: lp === null ? result : `${result} · ${lp} league point${lp === 1 ? '' : 's'}`,
  }
})

function problem(): string {
  const { a, b } = scores.value
  if (a === null || b === null) return 'Enter victory points for both players.'
  if (Number.isNaN(a) || Number.isNaN(b))
    return 'Victory points must be whole numbers from 0 to 100.'
  const link = reportLink.value.trim()
  if (link && !/^https:\/\/\S+$/i.test(link))
    return 'The battle report link must start with https://'
  return ''
}

async function openDialog(kind: 'result' | 'noshow') {
  if (kind === 'result') {
    formError.value = problem()
    if (formError.value) return
  } else {
    formError.value = ''
  }
  dialog.value = kind
  await nextTick()
  dialogFirstButton.value?.focus()
}

async function send() {
  if (!next.value || !dialog.value) return
  const opponent = next.value.opponentName
  busy.value = true
  try {
    if (dialog.value === 'result') {
      await submitResult(
        next.value.matchId,
        scores.value.a!,
        scores.value.b!,
        reportLink.value.trim() || null,
      )
      submitted.value = {
        title: 'Result submitted.',
        text: `Waiting for ${opponent} to confirm it. It's in the match history below, marked "Awaiting confirmation".`,
      }
    } else {
      await reportNoShow(next.value.matchId)
      submitted.value = {
        title: 'No-show reported.',
        text: `${opponent} has 48 hours to dispute it, then it confirms automatically. It's in the match history below.`,
      }
    }
    dialog.value = null
    emit('changed')
  } catch (e) {
    dialog.value = null
    formError.value = e instanceof ApiError ? e.message : 'Something went wrong. Try again.'
  } finally {
    busy.value = false
  }
}

function phaseSummary(p: PlayerMatches['phases'][number]) {
  return `${p.wins}–${p.losses}–${p.draws} · ${p.leaguePoints} LP · Elo ${signed(p.eloChange)}`
}
</script>

<template>
  <div class="matches">
    <div v-if="submitted" class="status-box" role="status">
      <strong>{{ submitted.title }}</strong> {{ submitted.text }}
    </div>

    <section v-if="next" class="card next-up" aria-labelledby="next-up-title">
      <div class="next-head">
        <span class="pill pill-warn">Next up</span>
        <h2 id="next-up-title">
          vs
          <RouterLink
            :to="{ name: 'player', params: { leagueId: league.id, playerId: next.opponentId } }"
          >
            {{ next.opponentName }}
          </RouterLink>
        </h2>
      </div>
      <p class="muted meta">
        <template v-if="next.opponentFaction">{{ next.opponentFaction }} · </template
        >{{ next.phaseName }} · {{ next.pointsLimit }} pts
      </p>

      <div v-if="next.canSubmit" class="result-form">
        <div class="fields">
          <div class="form-field">
            <label for="vp-for">Your victory points</label>
            <input
              id="vp-for"
              v-model="vpFor"
              type="number"
              inputmode="numeric"
              min="0"
              max="100"
            />
          </div>
          <div class="form-field">
            <label for="vp-against">{{ possessive(next.opponentName) }} victory points</label>
            <input
              id="vp-against"
              v-model="vpAgainst"
              type="number"
              inputmode="numeric"
              min="0"
              max="100"
            />
          </div>
          <div class="form-field wide">
            <label for="report-link"
              >Battle report link <span class="muted">(optional)</span></label
            >
            <input
              id="report-link"
              v-model="reportLink"
              type="url"
              inputmode="url"
              placeholder="https://"
            />
          </div>
        </div>
        <p class="preview" aria-live="polite">
          {{ outcome ? `Result: ${outcome.text}` : 'Enter both scores to see the result.' }}
        </p>
        <p v-if="formError" class="form-error" role="alert">{{ formError }}</p>
        <div class="btn-row">
          <button type="button" class="btn btn-primary" @click="openDialog('result')">
            Submit result
          </button>
          <button type="button" class="btn" @click="openDialog('noshow')">
            Opponent didn't show up
          </button>
          <span class="muted small">{{ next.opponentName }} will be asked to confirm it.</span>
        </div>
      </div>
      <p v-else class="muted">
        No result yet. One of the two players will enter it after the game.
      </p>
    </section>

    <!-- Confirmation dialogs -->
    <div
      v-if="dialog && next"
      class="dialog-backdrop"
      @keydown.esc="dialog = null"
      @click.self="dialog = null"
    >
      <div
        v-if="dialog === 'result'"
        class="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="confirm-title"
      >
        <h2 id="confirm-title">Submit this result?</h2>
        <dl class="confirm-list">
          <dt>Score</dt>
          <dd>You {{ scores.a }} – {{ scores.b }} {{ next.opponentName }}</dd>
          <dt>Result</dt>
          <dd>{{ outcome?.text }}</dd>
          <dt>Battle report</dt>
          <dd class="wrap">{{ reportLink.trim() || 'None' }}</dd>
        </dl>
        <p class="muted">
          {{ next.opponentName }} will be asked to confirm it. Once confirmed, the result is locked
          and league points and Elo are updated.
        </p>
        <div class="btn-row">
          <button ref="dialogFirstButton" type="button" class="btn" @click="dialog = null">
            Go back
          </button>
          <button type="button" class="btn btn-primary" :disabled="busy" @click="send">
            Yes, submit result
          </button>
        </div>
      </div>

      <div v-else class="dialog" role="dialog" aria-modal="true" aria-labelledby="noshow-title">
        <h2 id="noshow-title">Report a no-show?</h2>
        <p>Only report this if {{ next.opponentName }} didn't turn up for your game.</p>
        <ul class="noshow-list">
          <li>
            You win by default, <strong>{{ league.noShowWinnerScore }}–0</strong>, and get
            <strong>{{ nextPhase?.winPoints }} league points</strong>.
          </li>
          <li>{{ next.opponentName }} gets 0 league points.</li>
          <li>Elo doesn't change for either player.</li>
          <li>{{ possessive(next.opponentName) }} roster unlocks for changes.</li>
        </ul>
        <p class="muted">
          {{ next.opponentName }} is notified and has 48 hours to dispute it. After that it's
          confirmed automatically.
        </p>
        <div class="btn-row">
          <button ref="dialogFirstButton" type="button" class="btn" @click="dialog = null">
            Go back
          </button>
          <button type="button" class="btn btn-primary" :disabled="busy" @click="send">
            Yes, report no-show
          </button>
        </div>
      </div>
    </div>

    <p v-if="!matches.phases.length" class="card muted">No games played yet.</p>

    <section v-for="phase in matches.phases" :key="phase.phaseId" class="card">
      <div class="card-head">
        <h2>{{ phase.name }} · {{ phase.pointsLimit }} pts</h2>
        <span class="card-note">{{ phaseSummary(phase) }}</span>
      </div>
      <div class="table-scroll">
        <table class="data-table history-table">
          <thead>
            <tr>
              <th>Date</th>
              <th>Opponent</th>
              <th>Result</th>
              <th class="num">VP</th>
              <th class="num">Elo</th>
              <th class="num">LP</th>
              <th>Report</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="m in phase.matches" :key="m.matchId">
              <td class="date">{{ shortDate(m.playedAt) }}</td>
              <td>
                <RouterLink
                  :to="{ name: 'player', params: { leagueId: league.id, playerId: m.opponentId } }"
                >
                  {{ m.opponentName }}
                </RouterLink>
                <span v-if="m.opponentFaction" class="muted">
                  · {{ m.opponentFaction
                  }}<template v-if="m.noShow && !m.noShowWasMe"> · did not show</template>
                </span>
              </td>
              <td>
                <span class="pill" :class="rowLabel(m).pill">{{ rowLabel(m).text }}</span>
              </td>
              <td class="num">{{ m.myVp }}–{{ m.opponentVp }}</td>
              <td
                class="num"
                :class="m.eloDelta == null ? 'muted' : m.eloDelta >= 0 ? 'up' : 'down'"
              >
                {{ m.eloDelta == null ? '—' : signed(m.eloDelta) }}
              </td>
              <td class="num">
                {{ m.status === 'Confirmed' && m.leaguePoints != null ? m.leaguePoints : '—' }}
              </td>
              <td>
                <a
                  v-if="m.battleReportUrl"
                  :href="m.battleReportUrl"
                  target="_blank"
                  rel="noopener noreferrer"
                >
                  Battle report
                </a>
                <span v-else class="muted">—</span>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>

<style scoped>
.matches {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.next-up {
  border-left: 4px solid var(--primary-accent);
}

.next-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.6rem;
}

.next-head h2 {
  margin: 0;
  font-size: 1.25rem;
}

.meta {
  margin: 0.25rem 0 0.875rem;
}

.fields {
  display: grid;
  align-items: end; /* inputs line up even when a label wraps */
  grid-template-columns: repeat(2, minmax(0, 11rem)) minmax(0, 1fr);
  gap: 0.875rem;
}

.preview {
  margin: 0.75rem 0;
  font-weight: 600;
}

.form-error {
  margin-bottom: 0.75rem;
}

.small {
  font-size: 0.85rem;
}

.date {
  white-space: nowrap;
  color: var(--text-muted);
}

.confirm-list {
  display: grid;
  grid-template-columns: auto 1fr;
  gap: 0.4rem 1rem;
  margin: 1rem 0 0;
}

.confirm-list dt {
  color: var(--text-muted);
}

.confirm-list dd {
  margin: 0;
}

.wrap {
  overflow-wrap: anywhere;
}

.noshow-list {
  padding-left: 1.2rem;
  margin: 0.5rem 0;
}

.history-table {
  table-layout: fixed;
  min-width: 44rem;
}

/* Same column widths in every phase table. */
.history-table th:nth-child(1) {
  width: 5.5rem;
}

.history-table th:nth-child(3) {
  width: 12rem;
}

.history-table th:nth-child(4),
.history-table th:nth-child(5) {
  width: 4.5rem;
}

.history-table th:nth-child(6) {
  width: 3rem;
}

.history-table th:nth-child(7) {
  width: 7.5rem;
}

@media (max-width: 720px) {
  .fields {
    grid-template-columns: 1fr 1fr;
  }

  .wide {
    grid-column: 1 / -1;
  }

  .btn-row .btn {
    flex: 1 1 100%;
  }
}
</style>
