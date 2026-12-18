<script setup lang="ts">
import { computed, ref } from 'vue'
import * as api from '@/api/client'
import ModalDialog from '@/components/ModalDialog.vue'
import { plural } from '@/utils/format'

// The Admin page's Create league pop-up. `players` are the accounts that can be made its manager; `created` hands
// back the new league (the Admin page refreshes its lists and closes this).
const props = defineProps<{ players: api.AdminPlayer[] }>()
const emit = defineEmits<{ close: []; created: [league: api.AdminLeague] }>()

const busy = ref(false)
const dialogError = ref('')
function close() {
  if (!busy.value) emit('close')
}

// Create a league (canvas: Admin boards). Phases read as summaries; one opens at a time to edit.
// Each round runs roundLengthDays and must be played by 11:59 PM on its last day, in the admin's time zone: the API
// draws every round from the start date and stores the deadlines in UTC.
const GAME_SYSTEMS = ['Warhammer 40,000']
const POINT_LIMITS = [500, 750, 1000, 1250, 1500, 1750, 2000, 2500, 3000]
type PhaseForm = api.CreatePhaseRequest
const phaseOf = (pointsLimit: number, eloKFactor: number, winPoints = 3): PhaseForm => ({
  pointsLimit,
  rounds: 4,
  winPoints,
  drawPoints: 2,
  lossPoints: 1,
  maxPaintPoints: 3,
  eloKFactor,
})
// The usual growth league: 500 / 1000 / 1500 / 2000 points, the last phase's win worth 5, K 5 / 10 / 10 / 20.
const growthPhases = () => [
  phaseOf(500, 5),
  phaseOf(1000, 10),
  phaseOf(1500, 10),
  phaseOf(2000, 20, 5),
]
// A league without phases has one set of scoring (and a standard 2000-point limit for rosters), and no painting.
const NO_PHASE_POINTS = 2000
const blankForm = () => ({
  name: '',
  gameSystem: GAME_SYSTEMS[0]!,
  startDate: '',
  startingElo: 1500,
  managerId: '',
  usesPhases: true,
  roundLengthDays: 7,
  roundCount: 8,
  swissFromPoints: 2000,
  phases: growthPhases(),
  scoring: phaseOf(NO_PHASE_POINTS, 10),
})
const form = ref(blankForm())
const formErrors = ref<Record<string, string[]>>({})
const triedCreate = ref(false)
const openPhase = ref<number | null>(null)
// A field's error goes away as soon as they change it.
function clearError(key: string) {
  formErrors.value = Object.fromEntries(Object.entries(formErrors.value).filter(([k]) => k !== key))
}
// Scoring errors go away as soon as they change anything in the phases or scoring.
function clearPhaseErrors() {
  formErrors.value = Object.fromEntries(
    Object.entries(formErrors.value).filter(([k]) => !k.startsWith('phases')),
  )
}
function togglePhase(i: number) {
  openPhase.value = openPhase.value === i ? null : i
}
function addPhase() {
  clearPhaseErrors()
  const phases = form.value.phases
  const last = phases[phases.length - 1] ?? phaseOf(500, 10)
  phases.push({ ...last, pointsLimit: Math.min(3000, last.pointsLimit + 500) })
  openPhase.value = phases.length - 1
}
function removeLastPhase() {
  clearPhaseErrors()
  if (form.value.phases.length > 1) form.value.phases.pop()
  openPhase.value = null
}
const phaseHeadline = (p: PhaseForm) =>
  `${p.pointsLimit} points · ${plural(p.rounds || 0, 'round', 'rounds')}`
const phaseScoring = (p: PhaseForm) =>
  `Win ${p.winPoints} · Draw ${p.drawPoints} · Loss ${p.lossPoints} · Paint ${p.maxPaintPoints} · Elo K ${p.eloKFactor}`

// Pairings: round robin until the first phase at the Swiss-from limit, then Swiss to the end (MatchPairing).
const pairPlanText = computed(() => {
  const limit = form.value.swissFromPoints
  let before = 0
  const at = form.value.phases.findIndex((p) => {
    if (Number(p.pointsLimit) >= limit) return true
    before += Number(p.rounds) || 0
    return false
  })
  if (at < 0) return `No phase reaches ${limit} points, so every round is round robin.`
  if (at === 0) return 'Every round is Swiss.'
  return `Round robin in ${at === 1 ? 'phase 1' : `phases 1–${at}`} (rounds 1–${before}), then Swiss from phase ${at + 1} (round ${before + 1}). Managers can change it later on the Manage page.`
})

// Projected end: the last round's last day at 11:59 PM, in this browser's time zone. Counted in calendar days, so a
// clock change during the league doesn't move it.
const totalRounds = computed(() =>
  form.value.usesPhases
    ? form.value.phases.reduce((t, p) => t + (Number(p.rounds) || 0), 0)
    : Number(form.value.roundCount) || 0,
)
const totalDays = computed(() => totalRounds.value * (Number(form.value.roundLengthDays) || 0))
const projectedEnd = computed(() => {
  const [y, m, d] = form.value.startDate.split('-').map(Number)
  if (!y || !m || !d || totalDays.value <= 0) return null
  return new Date(y, m - 1, d + totalDays.value - 1, 23, 59)
})
const projectedEndText = computed(() => {
  if (!form.value.startDate) return 'Pick a start date'
  const end = projectedEnd.value
  if (!end) return 'Set the round length'
  const day = end.toLocaleDateString('en-US', {
    weekday: 'short',
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  })
  const time = end.toLocaleTimeString('en-US', {
    hour: 'numeric',
    minute: '2-digit',
    timeZoneName: 'short',
  })
  return `${day}, ${time}`
})
const startError = computed(
  () =>
    formErrors.value.startDate?.[0] ??
    (triedCreate.value && !form.value.startDate ? 'Pick a start date.' : ''),
)
// Scoring errors from the API ("phases[1].WinPoints") as "Phase 2: …".
const phaseErrors = computed(() =>
  Object.entries(formErrors.value)
    .filter(([k]) => k.startsWith('phases'))
    .flatMap(([k, messages]) => {
      const n = /^phases\[(\d+)\]/.exec(k)?.[1]
      const prefix = n !== undefined && form.value.usesPhases ? `Phase ${Number(n) + 1}: ` : ''
      return messages.map((m) => prefix + m)
    }),
)
const otherErrors = computed(() =>
  [
    'roundLengthDays',
    'swissFromPoints',
    'timeZone',
    'gameSystem',
    'startingElo',
    'managerPlayerId',
    '',
  ].flatMap((k) => formErrors.value[k] ?? []),
)

const managerChoices = computed(() =>
  props.players.map((p) => ({
    value: String(p.id),
    label: p.isYou ? `${p.displayName} (you)` : p.displayName,
  })),
)
async function submitCreate() {
  formErrors.value = {}
  dialogError.value = ''
  triedCreate.value = true
  const f = form.value
  const errors: Record<string, string[]> = {}
  if (!f.name.trim()) errors.name = ['Give the league a name.']
  if (!f.startDate) errors.startDate = ['Pick a start date.']
  if (Object.keys(errors).length) {
    formErrors.value = errors
    return
  }
  const num = (v: unknown, fallback: number) =>
    v === '' || v === null || Number.isNaN(Number(v)) ? fallback : Number(v)
  const phases = f.usesPhases
    ? f.phases
    : [
        {
          ...f.scoring,
          pointsLimit: NO_PHASE_POINTS,
          rounds: num(f.roundCount, 0),
          maxPaintPoints: 0,
        },
      ]
  busy.value = true
  try {
    const created = await api.createLeague({
      name: f.name.trim(),
      gameSystem: f.gameSystem,
      startDate: f.startDate,
      startingElo: num(f.startingElo, 1500),
      managerPlayerId: f.managerId ? Number(f.managerId) : null,
      usesPhases: f.usesPhases,
      roundLengthDays: num(f.roundLengthDays, 0),
      swissFromPoints: f.swissFromPoints,
      timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone,
      phases: phases.map((p) => ({
        pointsLimit: num(p.pointsLimit, 0),
        rounds: num(p.rounds, 0),
        winPoints: num(p.winPoints, -1),
        drawPoints: num(p.drawPoints, -1),
        lossPoints: num(p.lossPoints, -1),
        maxPaintPoints: num(p.maxPaintPoints, -1),
        eloKFactor: num(p.eloKFactor, 0),
      })),
    })
    busy.value = false
    emit('created', created)
  } catch (e) {
    busy.value = false
    if (e instanceof api.ApiError && Object.keys(e.fieldErrors).length)
      formErrors.value = e.fieldErrors
    else dialogError.value = api.errorMessage(e, 'Could not create the league.')
  }
}
</script>

<template>
  <ModalDialog labelledby="create-title" panel-class="wide-dialog" @close="close">
    <h2 id="create-title" class="create-title">Create a league</h2>
    <form class="stack create-form" novalidate @submit.prevent="submitCreate">
      <div class="form-field">
        <label for="league-name">League name</label>
        <input
          id="league-name"
          v-model="form.name"
          @input="clearError('name')"
          data-autofocus
          type="text"
          maxlength="80"
          placeholder="e.g. Spring Crusade 2027"
          :aria-invalid="!!formErrors.name"
          aria-describedby="league-name-error"
        />
        <p v-if="formErrors.name" id="league-name-error" class="form-error">
          {{ formErrors.name[0] }}
        </p>
      </div>
      <div class="form-field">
        <label for="league-system">Game system</label>
        <select id="league-system" v-model="form.gameSystem">
          <option v-for="g in GAME_SYSTEMS" :key="g">{{ g }}</option>
        </select>
      </div>
      <div class="field-row">
        <div class="form-field grow">
          <label for="league-start">Start date</label>
          <input
            id="league-start"
            v-model="form.startDate"
            @input="clearError('startDate')"
            type="date"
            required
            :aria-invalid="!!startError"
            aria-describedby="league-start-error"
          />
          <p v-if="startError" id="league-start-error" class="form-error">{{ startError }}</p>
        </div>
        <div class="form-field grow">
          <label for="league-elo">Starting Elo</label>
          <input
            id="league-elo"
            v-model.number="form.startingElo"
            type="number"
            min="100"
            max="3000"
          />
        </div>
      </div>
      <div class="form-field">
        <label for="league-manager">League manager</label>
        <select id="league-manager" v-model="form.managerId">
          <option value="">No one yet</option>
          <option v-for="m in managerChoices" :key="m.value" :value="m.value">
            {{ m.label }}
          </option>
        </select>
      </div>

      <fieldset class="create-section">
        <legend>Schedule</legend>
        <div class="schedule-row">
          <div class="form-field">
            <label for="league-round-days">Round length</label>
            <span class="with-unit">
              <input
                id="league-round-days"
                v-model.number="form.roundLengthDays"
                class="num"
                type="number"
                min="1"
                max="60"
              />
              <span class="muted">days</span>
            </span>
          </div>
          <div v-if="!form.usesPhases" class="form-field">
            <label for="league-round-count">Rounds</label>
            <input
              id="league-round-count"
              v-model.number="form.roundCount"
              class="num"
              type="number"
              min="1"
              max="100"
            />
          </div>
          <label class="check use-phases">
            <input
              v-model="form.usesPhases"
              type="checkbox"
              @change="((openPhase = null), clearPhaseErrors())"
            />
            Use phases
          </label>
        </div>
      </fieldset>

      <fieldset v-if="form.usesPhases" class="create-section" @input="clearPhaseErrors">
        <legend>Phases and scoring</legend>
        <div
          v-for="(p, i) in form.phases"
          :key="i"
          class="phase-row"
          role="group"
          :aria-label="`Phase ${i + 1}`"
        >
          <span class="phase-num display" aria-hidden="true">{{ i + 1 }}</span>
          <div class="phase-body">
            <div class="phase-head">
              <span class="phase-headline">{{ phaseHeadline(p) }}</span>
              <button
                type="button"
                class="link-button"
                :aria-expanded="openPhase === i"
                :aria-label="(openPhase === i ? 'Done editing phase ' : 'Edit phase ') + (i + 1)"
                @click="togglePhase(i)"
              >
                {{ openPhase === i ? 'Done' : 'Edit' }}
              </button>
              <button
                v-if="i === form.phases.length - 1 && form.phases.length > 1"
                type="button"
                class="icon-button danger-icon"
                :aria-label="`Delete phase ${i + 1}`"
                :title="`Delete phase ${i + 1}`"
                @click="removeLastPhase"
              >
                <svg
                  width="18"
                  height="18"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                  aria-hidden="true"
                >
                  <path
                    d="M4 7h16M10 11v6M14 11v6M6 7l1 12a2 2 0 0 0 2 2h6a2 2 0 0 0 2-2l1-12M9 7V4h6v3"
                  />
                </svg>
              </button>
              <span v-else class="icon-space" aria-hidden="true"></span>
            </div>
            <p v-if="openPhase !== i" class="phase-scoring">{{ phaseScoring(p) }}</p>
            <template v-else>
              <div class="phase-fields">
                <div class="form-field">
                  <label :for="`phase-${i}-points`">Points limit</label>
                  <select :id="`phase-${i}-points`" v-model.number="p.pointsLimit" class="points">
                    <option
                      v-for="v in POINT_LIMITS.includes(p.pointsLimit)
                        ? POINT_LIMITS
                        : [...POINT_LIMITS, p.pointsLimit].sort((x, y) => x - y)"
                      :key="v"
                      :value="v"
                    >
                      {{ v }} points
                    </option>
                  </select>
                </div>
                <div class="form-field">
                  <label :for="`phase-${i}-rounds`">Rounds</label>
                  <input
                    :id="`phase-${i}-rounds`"
                    v-model.number="p.rounds"
                    class="num"
                    type="number"
                    min="1"
                    max="30"
                  />
                </div>
              </div>
              <div class="score-grid">
                <div class="form-field">
                  <label :for="`phase-${i}-win`">Win</label>
                  <input
                    :id="`phase-${i}-win`"
                    v-model.number="p.winPoints"
                    type="number"
                    min="0"
                    max="20"
                  />
                </div>
                <div class="form-field">
                  <label :for="`phase-${i}-draw`">Draw</label>
                  <input
                    :id="`phase-${i}-draw`"
                    v-model.number="p.drawPoints"
                    type="number"
                    min="0"
                    max="20"
                  />
                </div>
                <div class="form-field">
                  <label :for="`phase-${i}-loss`">Loss</label>
                  <input
                    :id="`phase-${i}-loss`"
                    v-model.number="p.lossPoints"
                    type="number"
                    min="0"
                    max="20"
                  />
                </div>
                <div class="form-field">
                  <label :for="`phase-${i}-paint`">Paint</label>
                  <input
                    :id="`phase-${i}-paint`"
                    v-model.number="p.maxPaintPoints"
                    type="number"
                    min="0"
                    max="20"
                  />
                </div>
                <div class="form-field">
                  <label :for="`phase-${i}-k`"
                    ><abbr title="Elo K-factor: how far one game moves a rating">Elo K</abbr></label
                  >
                  <input
                    :id="`phase-${i}-k`"
                    v-model.number="p.eloKFactor"
                    type="number"
                    min="1"
                    max="50"
                  />
                </div>
              </div>
            </template>
          </div>
        </div>
        <div v-if="form.phases.length < 12" class="add-phase-row">
          <button
            type="button"
            class="icon-button add-icon"
            aria-label="Add phase"
            title="Add phase"
            @click="addPhase"
          >
            <svg
              width="18"
              height="18"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2.2"
              stroke-linecap="round"
              aria-hidden="true"
            >
              <path d="M12 5v14M5 12h14" />
            </svg>
          </button>
        </div>
      </fieldset>

      <fieldset v-else class="create-section" @input="clearPhaseErrors">
        <legend>Scoring</legend>
        <div class="score-grid">
          <div class="form-field">
            <label for="score-win">Win</label>
            <input
              id="score-win"
              v-model.number="form.scoring.winPoints"
              type="number"
              min="0"
              max="20"
            />
          </div>
          <div class="form-field">
            <label for="score-draw">Draw</label>
            <input
              id="score-draw"
              v-model.number="form.scoring.drawPoints"
              type="number"
              min="0"
              max="20"
            />
          </div>
          <div class="form-field">
            <label for="score-loss">Loss</label>
            <input
              id="score-loss"
              v-model.number="form.scoring.lossPoints"
              type="number"
              min="0"
              max="20"
            />
          </div>
          <div class="form-field">
            <label for="score-k"
              ><abbr title="Elo K-factor: how far one game moves a rating">Elo K</abbr></label
            >
            <input
              id="score-k"
              v-model.number="form.scoring.eloKFactor"
              type="number"
              min="1"
              max="50"
            />
          </div>
        </div>
      </fieldset>

      <fieldset class="create-section">
        <legend>Pairings</legend>
        <div v-if="form.usesPhases" class="pairing-row">
          <div class="form-field">
            <label for="league-swiss-from">Swiss from</label>
            <select
              id="league-swiss-from"
              v-model.number="form.swissFromPoints"
              class="points"
              aria-describedby="league-pair-plan"
            >
              <option v-for="v in POINT_LIMITS" :key="v" :value="v">{{ v }} points</option>
            </select>
          </div>
          <p id="league-pair-plan" class="hint pair-plan">{{ pairPlanText }}</p>
        </div>
        <p v-else class="hint">Pairings: Swiss every round.</p>
      </fieldset>
      <p v-for="m in phaseErrors" :key="m" class="form-error">{{ m }}</p>

      <div class="projected" role="status" aria-live="polite">
        <span class="projected-label">Projected end</span>
        <span class="projected-date display">{{ projectedEndText }}</span>
        <span class="muted">{{ plural(totalDays, 'day', 'days') }}</span>
      </div>

      <p v-for="m in otherErrors" :key="m" class="form-error">{{ m }}</p>
      <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
      <div class="btn-row">
        <button type="button" class="btn" :disabled="busy" @click="close">Cancel</button>
        <button type="submit" class="btn btn-primary" :disabled="busy">
          {{ busy ? 'Creating…' : 'Create league' }}
        </button>
      </div>
    </form>
  </ModalDialog>
</template>

<style scoped>
h2 {
  margin: 0;
  font-size: 1.25rem;
}

h3 {
  margin: 0 0 0.25rem;
  font-size: 1rem;
}

p {
  margin: 0;
}

.link-button {
  border: none;
  background: transparent;
  color: var(--link);
  font: inherit;
  font-size: 0.9rem;
  font-weight: 600;
  text-decoration: underline;
  cursor: pointer;
  padding: 0.4rem 0;
}

/* Dialogs */
:deep(.wide-dialog) {
  max-width: 30rem;
  /* The Create league form can be taller than the window (an open phase, many phases): scroll inside it. */
  max-height: calc(100vh - 2rem);
  max-height: calc(100dvh - 2rem);
  overflow-y: auto;
}

.stack {
  display: flex;
  flex-direction: column;
  gap: 0.9rem;
}

.field-row {
  display: flex;
  flex-wrap: wrap;
  gap: 0.9rem;
}

.field-row .grow {
  flex: 1 1 12rem;
}

/* ---- Create a league (canvas: Admin boards) ----
   One quiet field style: a sunken box with an underline, small uppercase labels. Phases read as summaries;
   one opens at a time to edit. */
.create-title {
  margin-bottom: 1rem;
}

.create-form {
  gap: 0.9rem;
}

.create-form .form-field label {
  font-size: 0.75rem;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  color: var(--text-muted);
}

.create-form .form-field abbr {
  text-decoration: none;
}

.create-form .form-field input,
.create-form .form-field select {
  min-height: 2.5rem;
  padding: 0.35rem 0.5rem;
  border: none;
  border-bottom: 1.5px solid var(--border-strong);
  border-radius: 6px 6px 0 0;
  background: var(--surface-sunken);
  font-variant-numeric: tabular-nums;
}

.create-form .form-field input:focus,
.create-form .form-field select:focus {
  border-bottom-color: var(--primary-accent);
}

.create-form .form-field input[aria-invalid='true'] {
  border-bottom-color: var(--error-border);
}

.create-form .field-row .grow {
  flex: 1 1 9rem;
}

.create-section {
  border: none;
  border-top: 1px solid var(--border);
  margin: 0.25rem 0 0;
  padding: 0.4rem 0 0;
  min-width: 0;
}

.create-section legend {
  padding: 0 0.6rem 0 0;
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--text-accent);
}

.schedule-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.75rem 1.5rem;
  padding-top: 0.25rem;
}

.with-unit {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}

.create-form input.num {
  width: 4rem;
}

.use-phases {
  align-items: center;
  min-height: 2.75rem;
  font-weight: 600;
}

.use-phases input {
  margin: 0;
}

.phase-row {
  display: grid;
  grid-template-columns: 2.1rem minmax(0, 1fr);
  column-gap: 0.75rem;
  padding: 0.6rem 0;
}

.phase-row + .phase-row {
  border-top: 1px solid var(--border);
}

.phase-num {
  font-size: 1.6rem;
  font-weight: 700;
  line-height: 2.25rem;
  color: var(--text-accent);
  font-variant-numeric: tabular-nums;
}

.phase-head {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  min-height: 2.25rem;
}

.phase-headline {
  flex: 1 1 auto;
  min-width: 0;
  font-weight: 600;
}

.phase-scoring {
  margin: -0.1rem 0 0;
  font-size: 0.8rem;
  color: var(--text-muted);
  font-variant-numeric: tabular-nums;
}

.phase-fields {
  display: flex;
  gap: 0.9rem;
  margin-top: 0.6rem;
}

.create-form select.points {
  width: 9rem;
  font-weight: 600;
}

.pairing-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.5rem 1.25rem;
}

.pair-plan {
  flex: 1 1 14rem;
  margin: 0 0 0.6rem;
}

.score-grid {
  display: grid;
  grid-template-columns: repeat(5, minmax(0, 3.5rem));
  gap: 0.6rem;
  margin-top: 0.6rem;
}

.icon-button,
.icon-space {
  flex-shrink: 0;
  width: 2.25rem;
  height: 2.25rem;
}

.icon-button {
  display: inline-grid;
  place-items: center;
  padding: 0;
  border: 1px solid transparent;
  border-radius: 8px;
  background: transparent;
  cursor: pointer;
}

.danger-icon {
  color: var(--danger-text);
}

.danger-icon:hover {
  background: var(--danger-hover-bg);
}

.add-icon {
  border-color: var(--border-strong);
  color: var(--text-accent);
}

.add-icon:hover {
  background: var(--surface-sunken);
}

.add-phase-row {
  border-top: 1px solid var(--border);
  padding: 0.6rem 0 0.1rem;
}

.projected {
  display: flex;
  flex-direction: column;
  padding: 0.75rem 0.9rem;
  border: 1px solid var(--accent-soft);
  border-radius: 10px;
  background: var(--highlight-bg);
}

.projected-label {
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--text-accent);
}

.projected-date {
  font-size: 1.5rem;
  font-weight: 700;
  line-height: 1.2;
}

@media (max-width: 560px) {
  .phase-row {
    grid-template-columns: 1.5rem minmax(0, 1fr);
    column-gap: 0.5rem;
  }

  .score-grid {
    grid-template-columns: repeat(5, minmax(0, 1fr));
    gap: 0.5rem;
  }

  .projected-date {
    font-size: 1.3rem;
  }
}

.error-box {
  margin-top: 0.75rem;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--error-bg);
  border: 1px solid var(--error-border);
  color: var(--error-text);
  font-size: 0.9rem;
}

.form-field input[aria-invalid='true'] {
  border-color: var(--error-border);
}

.check {
  display: flex;
  align-items: flex-start;
  gap: 0.6rem;
  font-size: 0.9rem;
  cursor: pointer;
}

.check input {
  width: 1.1rem;
  height: 1.1rem;
  margin: 0.15rem 0 0;
  flex-shrink: 0;
  accent-color: var(--primary);
}
</style>
