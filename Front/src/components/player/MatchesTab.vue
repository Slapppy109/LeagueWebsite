<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import {
  ApiError,
  reportNoShow,
  submitResult,
  FORCE_DISPOSITIONS,
  dispositionLabel,
  type ForceDisposition,
  type LeagueDetail,
  type PlayerMatches,
} from '@/api/client'
import { armyLine, eloChange, possessive, recordText, shortDate } from '@/utils/format'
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
// The Force Dispositions picked for this battle; they start as each player's roster default.
const myDisposition = ref<ForceDisposition | ''>('')
const opponentDisposition = ref<ForceDisposition | ''>('')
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
    myDisposition.value = next.value?.myDisposition ?? ''
    opponentDisposition.value = next.value?.opponentDisposition ?? ''
    formError.value = ''
  },
  { immediate: true },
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
  if (!myDisposition.value || !opponentDisposition.value)
    return 'Pick the force disposition each army used.'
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
        myDisposition.value || null,
        opponentDisposition.value || null,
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

/** The Report column only shows in a phase where at least one game has a battle report. */
const hasReports = (p: PlayerMatches['phases'][number]) =>
  p.matches.some((m) => !!m.battleReportUrl)

function phaseSummary(p: PlayerMatches['phases'][number]) {
  return `${recordText(p)} · ${p.leaguePoints} LP · Elo ${eloChange(p.eloChange)}`
}

// "Enter result" on My leagues links here with #result: bring the form into view (below the sticky tabs on phones).
const route = useRoute()
onMounted(async () => {
  if (route.hash !== '#result') return
  await nextTick()
  document.getElementById('result')?.scrollIntoView({ block: 'start' })
})
</script>

<template>
  <div class="matches">
    <div v-if="submitted" class="status-box" role="status">
      <strong>{{ submitted.title }}</strong> {{ submitted.text }}
    </div>

    <section v-if="next" id="result" class="card next-up" aria-labelledby="next-up-title">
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
        <template v-if="next.opponentFaction"
          >{{ armyLine(next.opponentFaction, next.opponentDisposition) }} · </template
        >{{ league.usesPhases ? `${next.phaseName} · ` : '' }}{{ next.pointsLimit }} pts
      </p>

      <div v-if="next.canSubmit" class="result-form">
        <!-- Each pair is grouped under one heading with short "You" / opponent labels, so the two fields line up
             (long labels of different lengths pushed them apart on phones). -->
        <fieldset class="pair dispositions">
          <legend>Force disposition</legend>
          <div class="form-field">
            <label for="disp-for">You</label>
            <select id="disp-for" v-model="myDisposition">
              <option value="" disabled>Choose…</option>
              <option v-for="d in FORCE_DISPOSITIONS" :key="d.value" :value="d.value">
                {{ d.label }}
              </option>
            </select>
          </div>
          <div class="form-field">
            <label for="disp-against">{{ next.opponentName }}</label>
            <select id="disp-against" v-model="opponentDisposition">
              <option value="" disabled>Choose…</option>
              <option v-for="d in FORCE_DISPOSITIONS" :key="d.value" :value="d.value">
                {{ d.label }}
              </option>
            </select>
          </div>
        </fieldset>
        <fieldset class="pair">
          <legend>Victory points</legend>
          <div class="form-field">
            <label for="vp-for">You</label>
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
            <label for="vp-against">{{ next.opponentName }}</label>
            <input
              id="vp-against"
              v-model="vpAgainst"
              type="number"
              inputmode="numeric"
              min="0"
              max="100"
            />
          </div>
        </fieldset>
        <div class="fields">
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
        <p class="preview" :class="{ waiting: !outcome }" aria-live="polite">
          {{ outcome ? `Result: ${outcome.text}` : 'Enter both scores to see the result.' }}
        </p>
        <p v-if="formError" class="form-error" role="alert">{{ formError }}</p>
        <div class="btn-row">
          <button type="button" class="btn btn-primary" @click="openDialog('result')">
            Submit result
          </button>
          <span class="muted small">{{ next.opponentName }} will be asked to confirm it.</span>
          <!-- Rarer and harder to undo than a result, so it's a quiet link rather than a second button. -->
          <button type="button" class="link-button no-show hit" @click="openDialog('noshow')">
            Opponent didn't show up?
          </button>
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
          <dt>Dispositions</dt>
          <dd>
            You: {{ dispositionLabel(myDisposition || null) }} · {{ next.opponentName }}:
            {{ dispositionLabel(opponentDisposition || null) }}
          </dd>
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
        <h2>{{ league.usesPhases ? `${phase.name} · ${phase.pointsLimit} pts` : 'Games' }}</h2>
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
              <th v-if="hasReports(phase)">Report</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="m in phase.matches" :key="m.matchId">
              <td class="date">{{ shortDate(m.playedAt) }}</td>
              <td class="who">
                <RouterLink
                  class="hit"
                  :to="{ name: 'player', params: { leagueId: league.id, playerId: m.opponentId } }"
                >
                  {{ m.opponentName }}
                </RouterLink>
                <span v-if="m.opponentFaction" class="muted">
                  · {{ armyLine(m.opponentFaction, m.opponentDisposition)
                  }}<template v-if="m.noShow && !m.noShowWasMe"> · did not show</template>
                </span>
              </td>
              <td class="result">
                <span class="pill" :class="rowLabel(m).pill">{{ rowLabel(m).text }}</span>
              </td>
              <td class="num vp">{{ m.myVp }}–{{ m.opponentVp }}</td>
              <td
                class="num elo"
                :class="m.eloDelta == null ? 'muted' : m.eloDelta >= 0 ? 'up' : 'down'"
              >
                <span class="phone-label">Elo </span
                >{{ m.eloDelta == null ? '—' : eloChange(m.eloDelta) }}
              </td>
              <td class="num lp">
                {{ m.status === 'Confirmed' && m.leaguePoints != null ? m.leaguePoints : '—'
                }}<span class="phone-label"> LP</span>
              </td>
              <td
                v-if="hasReports(phase)"
                class="report"
                :class="{ 'no-report': !m.battleReportUrl }"
              >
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
  /* room for the sticky header and tabs when "Enter result" scrolls here */
  scroll-margin-top: calc(var(--header-height, 0px) + 3.5rem);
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

.pair {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 14rem));
  gap: 0.875rem;
  margin: 0 0 0.875rem;
  padding: 0;
  border: none;
  min-width: 0;
}

.pair legend {
  padding: 0;
  margin-bottom: 0.4rem;
  font-weight: 600;
}

.pair label {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-weight: 400;
  color: var(--text-muted);
}

.fields {
  display: grid;
  grid-template-columns: minmax(0, 29rem);
  gap: 0.875rem;
}

.preview {
  margin: 0.75rem 0;
  font-weight: 600;
}

/* Before both scores are in, the line is a hint, not a message. */
.preview.waiting {
  font-weight: 400;
  color: var(--text-muted);
}

.no-show {
  font-size: 0.9rem;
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

/* Column headings shown inside the cells on phones only. */
.phone-label {
  display: none;
}

@media (max-width: 720px) {
  .fields {
    grid-template-columns: 1fr 1fr;
  }

  .pair {
    grid-template-columns: 1fr 1fr;
    gap: 0.625rem;
  }

  .fields {
    grid-template-columns: 1fr;
  }

  /* Disposition names are too long for half-width boxes: one per line, label beside the box. */
  .pair.dispositions {
    grid-template-columns: 1fr;
  }

  .btn-row .btn {
    flex: 1 1 100%;
  }

  /* History: each game becomes two lines (date and opponent, then result, score, Elo and LP) instead of a table
     too wide for the screen. The column headings move into the cells ("Elo +7.4", "3 LP"). */
  .history-table,
  .history-table tbody {
    display: block;
  }

  .history-table {
    min-width: 0;
  }

  .history-table thead {
    display: none;
  }

  .history-table tr {
    display: grid;
    grid-template-columns: auto minmax(0, 1fr) auto auto auto;
    grid-template-areas:
      'date who who who who'
      'result result vp elo lp'
      'report report report report report';
    align-items: center;
    gap: 0.35rem 0.75rem;
    padding: 0.6rem 0;
    border-bottom: 1px solid var(--border);
  }

  .history-table tr:last-child {
    border-bottom: none;
  }

  .history-table td {
    display: block;
    padding: 0;
    border: none;
  }

  .history-table .date {
    grid-area: date;
  }

  .history-table .who {
    grid-area: who;
    min-width: 0;
  }

  .history-table .result {
    grid-area: result;
  }

  .history-table .vp {
    grid-area: vp;
  }

  .history-table .elo {
    grid-area: elo;
  }

  .history-table .lp {
    grid-area: lp;
  }

  .history-table .report {
    grid-area: report;
    font-size: 0.85rem;
  }

  .history-table .no-report {
    display: none;
  }

  .phone-label {
    display: inline;
  }
}
</style>
