<script setup lang="ts">
import { computed, ref } from 'vue'
import {
  ApiError,
  updateRoster,
  FORCE_DISPOSITIONS,
  type ForceDisposition,
  type LeagueDetail,
  type PlayerRosters,
  type UsedRoster,
} from '@/api/client'
import { armyLine, shortDate } from '@/utils/format'

// Current roster (plain text, or a link) with an edit form for the owner, and every list used in league games.
const props = defineProps<{ league: LeagueDetail; rosters: PlayerRosters; isMe: boolean }>()
const emit = defineEmits<{ changed: [] }>()

const current = computed(() => props.rosters.current)
const hasRoster = computed(() => !!(current.value.listText || current.value.listUrl))

const editing = ref(false)
const format = ref<'text' | 'link'>('text')
const draftText = ref('')
const draftLink = ref('')
const faction = ref('')
const disposition = ref<ForceDisposition | ''>('')
const points = ref<string | number>('')
const error = ref('')
const saving = ref(false)
const saved = ref(false)

function startEdit() {
  const c = current.value
  format.value = c.listUrl ? 'link' : 'text'
  draftText.value = c.listText ?? ''
  draftLink.value = c.listUrl ?? ''
  faction.value = c.faction ?? ''
  disposition.value = c.forceDisposition ?? ''
  points.value = c.totalPoints != null ? String(c.totalPoints) : ''
  error.value = ''
  saved.value = false
  editing.value = true
}

async function save() {
  const limit = current.value.pointsLimit ?? 0
  const total = Number(points.value)
  const list = (format.value === 'text' ? draftText.value : draftLink.value).trim()
  if (!faction.value.trim()) return void (error.value = 'Enter your faction.')
  if (!disposition.value) return void (error.value = 'Pick your force disposition.')
  if (!Number.isInteger(total) || total < 1 || total > limit)
    return void (error.value = `Total points must be a whole number from 1 to ${limit}.`)
  if (!list)
    return void (error.value =
      format.value === 'text' ? 'Paste your list.' : 'Enter the link to your list.')
  if (format.value === 'link' && !/^https:\/\/\S+$/i.test(list))
    return void (error.value = 'The link must start with https://')

  saving.value = true
  error.value = ''
  try {
    await updateRoster(props.league.id, faction.value.trim(), total, list, disposition.value)
    editing.value = false
    saved.value = true
    emit('changed')
  } catch (e) {
    error.value = e instanceof ApiError ? e.message : 'Could not save the roster. Try again.'
  } finally {
    saving.value = false
  }
}

// Roster history: which entries have their list opened.
const openLists = ref(new Set<number>())
function toggleList(i: number) {
  const next = new Set(openLists.value)
  if (next.has(i)) next.delete(i)
  else next.add(i)
  openLists.value = next
}

function usedWhen(r: UsedRoster) {
  const from = shortDate(r.firstUsed)
  const to = shortDate(r.lastUsed)
  return from === to ? from : `${from} – ${to}`
}
</script>

<template>
  <div class="roster">
    <section class="card">
      <div class="card-head">
        <h2>
          <template v-if="current.phaseName && !league.usesPhases"
            >Roster · {{ current.pointsLimit }} pts</template
          >
          <template v-else-if="current.phaseName"
            >{{ current.phaseName }} roster · {{ current.pointsLimit }} pts</template
          >
          <template v-else>Roster</template>
        </h2>
        <span class="pill" :class="current.canEdit ? 'pill-win' : 'pill-draw'">
          {{ current.canEdit ? 'Can be changed' : 'Locked' }}
        </span>
      </div>

      <div v-if="saved" class="status-box saved" role="status">Roster saved.</div>

      <template v-if="!editing">
        <p v-if="hasRoster" class="muted meta">
          {{ armyLine(current.faction, current.forceDisposition) }} · {{ current.totalPoints }} /
          {{ current.pointsLimit }} pts · since
          {{ shortDate(current.updatedAt) }}
        </p>
        <p v-else class="muted meta">
          {{
            !current.phaseName
              ? league.usesPhases
                ? 'No phase is active.'
                : "The league hasn't started yet."
              : league.usesPhases
                ? 'No roster submitted for this phase yet.'
                : 'No roster submitted yet.'
          }}
        </p>

        <pre v-if="current.listText" class="list-text">{{ current.listText }}</pre>
        <a
          v-else-if="current.listUrl"
          :href="current.listUrl"
          target="_blank"
          rel="noopener noreferrer"
          class="link-card"
        >
          <svg viewBox="0 0 20 20" aria-hidden="true" class="icon">
            <path d="M8.5 11.5a3.5 3.5 0 0 0 5 0l2.5-2.5a3.5 3.5 0 0 0-5-5L10 5" />
            <path d="M11.5 8.5a3.5 3.5 0 0 0-5 0L4 11a3.5 3.5 0 0 0 5 5l1-1" />
          </svg>
          <span class="link-text">
            <span class="link-title">Open roster</span>
            <span class="link-url">{{ current.listUrl }}</span>
          </span>
          <svg viewBox="0 0 16 16" aria-hidden="true" class="icon small-icon">
            <path d="M9 3h4v4M13 3 7 9M11 9v4H3V5h4" />
          </svg>
        </a>

        <div v-if="isMe" class="owner-actions">
          <button v-if="current.canEdit" type="button" class="btn btn-primary" @click="startEdit">
            {{ hasRoster ? 'Edit roster' : 'Add roster' }}
          </button>
          <p v-else class="muted small">{{ current.lockReason }}</p>
        </div>
      </template>

      <form v-else class="edit" novalidate @submit.prevent="save">
        <div class="segmented" role="group" aria-label="Roster format">
          <button type="button" :aria-pressed="format === 'text'" @click="format = 'text'">
            Paste list
          </button>
          <button type="button" :aria-pressed="format === 'link'" @click="format = 'link'">
            Link
          </button>
        </div>

        <div v-if="format === 'text'" class="form-field">
          <label for="roster-text">Army list</label>
          <textarea
            id="roster-text"
            v-model="draftText"
            rows="14"
            spellcheck="false"
            maxlength="20000"
          ></textarea>
          <p class="hint">
            Paste your list as plain text, exactly as your list builder exports it.
          </p>
        </div>
        <div v-else class="form-field">
          <label for="roster-link">List link</label>
          <input
            id="roster-link"
            v-model="draftLink"
            type="url"
            inputmode="url"
            placeholder="https://"
          />
          <p class="hint">
            Must start with https://. Players will see this link instead of a list.
          </p>
        </div>

        <div class="pair">
          <div class="form-field">
            <label for="roster-faction">Faction</label>
            <input id="roster-faction" v-model="faction" maxlength="100" autocomplete="off" />
          </div>
          <div class="form-field">
            <label for="roster-disposition">Force disposition</label>
            <select
              id="roster-disposition"
              v-model="disposition"
              aria-describedby="disposition-hint"
            >
              <option value="" disabled>Choose…</option>
              <option v-for="d in FORCE_DISPOSITIONS" :key="d.value" :value="d.value">
                {{ d.label }}
              </option>
            </select>
          </div>
          <div class="form-field">
            <label for="roster-points">Total points</label>
            <input
              id="roster-points"
              v-model="points"
              type="number"
              inputmode="numeric"
              min="1"
              :max="current.pointsLimit ?? undefined"
            />
          </div>
        </div>

        <p id="disposition-hint" class="hint">
          The one you usually play with this list. You can pick a different one for each game when
          you enter its result.
        </p>
        <p v-if="error" class="form-error" role="alert">{{ error }}</p>
        <div class="btn-row">
          <button type="submit" class="btn btn-primary" :disabled="saving">Save roster</button>
          <button type="button" class="btn" @click="editing = false">Cancel</button>
        </div>
      </form>
    </section>

    <aside class="card history">
      <h2>Roster history</h2>
      <p class="muted small">Every roster used in league games, newest first.</p>
      <p v-if="!rosters.history.length" class="muted">No games played yet.</p>
      <ol>
        <li v-for="(r, i) in rosters.history" :key="i">
          <div class="history-head">
            <strong
              >{{ league.usesPhases ? `${r.phases.join(', ')} · ` : ''
              }}{{ r.totalPoints }} pts</strong
            >
            <span class="pill" :class="r.label === 'Current' ? 'pill-win' : 'pill-draw'">{{
              r.label
            }}</span>
          </div>
          <div class="muted small">
            {{ armyLine(r.faction, r.forceDisposition) }} · {{ usedWhen(r) }}
          </div>
          <a
            v-if="r.listUrl"
            :href="r.listUrl"
            target="_blank"
            rel="noopener noreferrer"
            class="small hit"
            >View list</a
          >
          <template v-else-if="r.listText">
            <button
              type="button"
              class="link-button small hit"
              :aria-expanded="openLists.has(i)"
              @click="toggleList(i)"
            >
              {{ openLists.has(i) ? 'Hide list' : 'View list' }}
            </button>
            <pre v-if="openLists.has(i)" class="list-text compact">{{ r.listText }}</pre>
          </template>
        </li>
      </ol>
      <p class="muted small">Each list is kept exactly as it was for the games it was used in.</p>
    </aside>
  </div>
</template>

<style scoped>
.roster {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 21rem;
  gap: 1rem;
  align-items: start;
}

.meta {
  margin: 0 0 0.75rem;
}

.list-text {
  margin: 0;
  padding: 0.875rem 1rem;
  background: var(--surface-sunken);
  border-radius: 8px;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.85rem;
  line-height: 1.55;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.list-text.compact {
  margin-top: 0.5rem;
  font-size: 0.78rem;
  max-height: 18rem;
  overflow: auto;
}

.link-card {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.875rem 1rem;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: var(--info-bg);
  text-decoration: none;
}

.icon {
  width: 1.25rem;
  height: 1.25rem;
  flex-shrink: 0;
  fill: none;
  stroke: var(--link);
  stroke-width: 1.8;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.small-icon {
  width: 1rem;
  height: 1rem;
}

.link-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
  flex: 1;
}

.link-title {
  font-weight: 600;
}

.link-url {
  font-size: 0.85rem;
  color: var(--text-muted);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.owner-actions {
  margin-top: 1rem;
}

.saved {
  margin-bottom: 0.75rem;
}

.edit {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
}

.segmented {
  display: inline-flex;
  align-self: flex-start;
  padding: 0.2rem;
  gap: 0.2rem;
  border-radius: 8px;
  background: var(--surface-sunken);
}

.segmented button {
  min-height: 2.5rem;
  padding: 0 0.9rem;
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
}

.pair {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 12rem) 9rem;
  gap: 0.875rem;
}

.history h2 {
  margin: 0;
  font-size: 1.25rem;
}

.history ol {
  list-style: none;
  margin: 0.75rem 0;
  padding: 0;
}

.history li {
  padding: 0.6rem 0;
  border-top: 1px solid var(--border);
}

.history-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.5rem;
}

.small {
  font-size: 0.85rem;
}

@media (max-width: 900px) {
  .roster {
    grid-template-columns: minmax(0, 1fr);
  }
}

@media (max-width: 640px) {
  .pair {
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  }

  .pair .form-field:first-child {
    grid-column: 1 / -1;
  }
}
</style>
