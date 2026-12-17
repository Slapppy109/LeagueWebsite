<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import * as api from '@/api/client'
import PageSkeleton from '@/components/PageSkeleton.vue'
import { shortDate } from '@/utils/format'

// Manage page, League points tab: deduct or award league points with a public reason, and the league's history.
const props = defineProps<{ leagueId: number }>()
const emit = defineEmits<{ notice: [text: string] }>()

const players = ref<api.PlayerListItem[]>([])
const history = ref<api.ManageAdjustment[]>([])
const loading = ref(true)
const error = ref('')

const playerId = ref<number | ''>('')
const kind = ref<'deduct' | 'award'>('deduct')
const points = ref(1)
const reason = ref('')
const saving = ref(false)
const formError = ref('')

async function load() {
  loading.value = true
  error.value = ''
  try {
    ;[players.value, history.value] = await Promise.all([
      api.getPlayers(props.leagueId),
      api.getAdjustments(props.leagueId),
    ])
  } catch (e) {
    error.value = e instanceof api.ApiError && e.message ? e.message : 'Could not load the league points.'
  } finally {
    loading.value = false
  }
}
onMounted(load)

const sorted = computed(() => [...players.value].sort((a, b) => a.displayName.localeCompare(b.displayName)))
const chosen = computed(() => players.value.find((p) => p.playerId === playerId.value) ?? null)
const signedPoints = computed(() => (kind.value === 'deduct' ? -points.value : points.value))
const pointsValid = computed(() => Number.isInteger(points.value) && points.value >= 1 && points.value <= api.ADJUST_MAX_POINTS)
const canSave = computed(() => chosen.value && pointsValid.value && reason.value.trim().length > 0 && !saving.value)
const change = (n: number) => (n > 0 ? `+${n}` : `−${Math.abs(n)}`)

async function save() {
  if (!canSave.value || !chosen.value) return
  saving.value = true
  formError.value = ''
  const who = chosen.value
  try {
    const saved = await api.adjustPoints(props.leagueId, who.playerId, signedPoints.value, reason.value.trim())
    history.value = [saved, ...history.value]
    who.leaguePoints += saved.points
    emit(
      'notice',
      `${change(saved.points)} league ${Math.abs(saved.points) === 1 ? 'point' : 'points'} for ${who.displayName}: they now have ${who.leaguePoints}.`,
    )
    reason.value = ''
    points.value = 1
    playerId.value = ''
  } catch (e) {
    formError.value = e instanceof api.ApiError && e.message ? e.message : 'Could not save the change.'
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <PageSkeleton v-if="loading" layout="rows" :count="4" />
  <div v-else-if="error" class="error-banner" role="alert">
    {{ error }} <button type="button" class="link-button" @click="load">Retry</button>
  </div>

  <template v-else>
    <section class="card" aria-labelledby="adjust-title">
      <div class="card-head">
        <h2 id="adjust-title">Deduct or award league points</h2>
      </div>
      <p class="muted intro">The reason is public: players see it on the standings.</p>

      <form class="adjust" @submit.prevent="save">
        <div class="form-field player">
          <label for="adj-player">Player</label>
          <select id="adj-player" v-model="playerId" :disabled="saving">
            <option value="">Choose a player…</option>
            <option v-for="p in sorted" :key="p.playerId" :value="p.playerId">
              {{ p.displayName }} · {{ p.leaguePoints }} pts
            </option>
          </select>
        </div>
        <div class="form-field">
          <span id="adj-kind" class="field-label">Change</span>
          <span class="segmented" role="group" aria-labelledby="adj-kind">
            <button type="button" :aria-pressed="kind === 'deduct'" @click="kind = 'deduct'">Deduct</button>
            <button type="button" :aria-pressed="kind === 'award'" @click="kind = 'award'">Award</button>
          </span>
        </div>
        <div class="form-field pts">
          <label for="adj-points">Points</label>
          <input
            id="adj-points"
            v-model.number="points"
            type="number"
            min="1"
            :max="api.ADJUST_MAX_POINTS"
            step="1"
            inputmode="numeric"
            :disabled="saving"
          />
        </div>
        <div class="form-field reason">
          <label for="adj-reason">Reason</label>
          <input
            id="adj-reason"
            v-model="reason"
            type="text"
            :maxlength="api.ADJUST_REASON_MAX"
            placeholder="e.g. Late list submission"
            aria-describedby="adj-reason-count"
            :disabled="saving"
          />
          <span id="adj-reason-count" class="hint">{{ reason.length }} / {{ api.ADJUST_REASON_MAX }}</span>
        </div>

        <div class="footer">
          <p class="preview" aria-live="polite">
            <template v-if="chosen && pointsValid">
              <strong>{{ chosen.displayName }}:</strong> {{ chosen.leaguePoints }} →
              <strong :class="kind === 'deduct' ? 'down' : 'up'">{{ chosen.leaguePoints + signedPoints }}</strong>
              league points
            </template>
            <template v-else-if="!pointsValid">Points go from 1 to {{ api.ADJUST_MAX_POINTS }}.</template>
            <span v-else class="muted">Choose a player to see the change.</span>
          </p>
          <button type="submit" class="btn btn-primary" :disabled="!canSave">
            {{ saving ? 'Saving…' : kind === 'deduct' ? 'Apply deduction' : 'Award points' }}
          </button>
        </div>
        <p v-if="formError" class="form-error" role="alert">{{ formError }}</p>
      </form>
    </section>

    <section class="card" aria-labelledby="history-title">
      <div class="card-head">
        <h2 id="history-title">History</h2>
      </div>
      <p v-if="!history.length" class="muted">No deductions or awards in this league yet.</p>
      <div v-else class="table-scroll">
        <table class="data-table">
          <thead>
            <tr>
              <th scope="col">Date</th>
              <th scope="col">Player</th>
              <th scope="col" class="num">Change</th>
              <th scope="col">Reason</th>
              <th scope="col">By</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="a in history" :key="a.id" :class="{ revoked: a.revoked }">
              <td class="nowrap">{{ shortDate(a.createdAt) }}</td>
              <td>{{ a.playerName }}</td>
              <td class="num" :class="a.points < 0 ? 'down' : 'up'">{{ change(a.points) }}</td>
              <td>
                {{ a.reason }} <span v-if="a.revoked" class="pill pill-draw">Revoked</span>
              </td>
              <td class="muted">{{ a.issuedByName }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </template>
</template>

<style scoped>
.intro {
  margin: -0.25rem 0 1rem;
  font-size: 0.9rem;
}

.adjust {
  display: grid;
  grid-template-columns: minmax(12rem, 1.3fr) auto 6rem minmax(14rem, 2fr);
  align-items: start;
  gap: 0.75rem 1rem;
}

.field-label {
  font-weight: 600;
  font-size: 0.85rem;
}

.adjust select {
  min-height: 2.75rem;
  padding: 0.4rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  font: inherit;
}

.pts input {
  font-variant-numeric: tabular-nums;
}

.footer {
  grid-column: 1 / -1;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  padding-top: 0.75rem;
  border-top: 1px solid var(--border);
}

.preview {
  margin: 0;
  font-variant-numeric: tabular-nums;
}

.adjust .form-error {
  grid-column: 1 / -1;
}

.up {
  color: var(--success-text);
}

.down {
  color: var(--danger-text);
}

.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
  font-weight: 600;
}

.nowrap {
  white-space: nowrap;
}

tr.revoked td:not(:last-child) {
  text-decoration: line-through;
  color: var(--text-muted);
}

@media (max-width: 720px) {
  .adjust {
    grid-template-columns: 1fr 6rem;
  }

  .player,
  .reason {
    grid-column: 1 / -1;
  }

  .footer .btn {
    width: 100%;
  }
}
</style>
