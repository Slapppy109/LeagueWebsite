<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import * as api from '@/api/client'
import PageSkeleton from '@/components/PageSkeleton.vue'
import { deadline, shortDate } from '@/utils/format'

// Manage page, Paint points tab: every player's before and after photo for the current phase, and their score.
// A player can be scored once both photos are in; scoring closes their uploads for the phase. Change re-scores.
const props = defineProps<{ leagueId: number }>()
const emit = defineEmits<{ notice: [text: string] }>()

const data = ref<api.ManagePainting | null>(null)
const loading = ref(true)
const error = ref('')
/** The points chosen in each player's dropdown ('' = not chosen yet). */
const picks = ref<Record<number, number | ''>>({})
/** Scored players whose score is open for changing. */
const reopened = ref<Set<number>>(new Set())
const busyId = ref<number | null>(null)
const rowError = ref<Record<number, string>>({})

async function load() {
  loading.value = true
  error.value = ''
  try {
    data.value = await api.getManagePainting(props.leagueId)
  } catch (e) {
    error.value = e instanceof api.ApiError && e.message ? e.message : 'Could not load the paint points.'
  } finally {
    loading.value = false
  }
}
onMounted(load)

type State = 'ready' | 'waiting' | 'awarded' | 'none'
const stateOf = (r: api.ManagePaintRow): State =>
  r.pointsAwarded !== null && !reopened.value.has(r.playerId)
    ? 'awarded'
    : r.beforePhotoId && r.afterPhotoId
      ? 'ready'
      : r.beforePhotoId
        ? 'waiting'
        : 'none'
const ORDER: Record<State, number> = { ready: 0, waiting: 1, awarded: 2, none: 3 }
const rows = computed(() =>
  (data.value?.players ?? [])
    .map((r) => ({ ...r, state: stateOf(r) }))
    .sort((a, b) => ORDER[a.state] - ORDER[b.state]),
)
const count = (s: State) => rows.value.filter((r) => r.state === s).length
const summary = computed(() =>
  [
    count('ready') && `${count('ready')} ready to score`,
    count('waiting') && `${count('waiting')} waiting`,
    count('awarded') && `${count('awarded')} awarded`,
  ]
    .filter(Boolean)
    .join(' · '),
)

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`
const status = (r: (typeof rows.value)[number]) =>
  ({
    ready: { text: 'Ready to score', pill: 'pill-warn', note: 'Both photos are in.' },
    waiting: { text: 'Waiting for after photo', pill: 'pill-draw', note: 'Before photo is in.' },
    awarded: {
      text: `${plural(r.pointsAwarded ?? 0, 'point', 'points')} awarded`,
      pill: 'pill-win',
      note: `On ${shortDate(r.awardedAt)}. Uploads closed.`,
    },
    none: { text: 'No photos', pill: 'outline', note: 'No before photo yet.' },
  })[r.state]

const photoUrl = (id: string) => `/api/photos/${id}`

// Clicking a thumbnail opens both photos large, side by side, to score from. Clicking outside, Esc or Close shuts
// it, and focus goes back to the thumbnail.
const viewing = ref<api.ManagePaintRow | null>(null)
const viewerClose = ref<HTMLButtonElement | null>(null)
let opener: HTMLElement | null = null
async function view(r: api.ManagePaintRow, e: MouseEvent) {
  opener = e.currentTarget as HTMLElement
  viewing.value = r
  await nextTick()
  viewerClose.value?.focus()
}
function closeViewer() {
  viewing.value = null
  opener?.focus()
}
const points = computed(() => Array.from({ length: (data.value?.phase.maxPaintPoints ?? 0) + 1 }, (_, i) => i))
const upcoming = computed(() => data.value?.phase.status === 'Upcoming')

function change(r: api.ManagePaintRow) {
  reopened.value = new Set(reopened.value).add(r.playerId)
  picks.value[r.playerId] = r.pointsAwarded ?? ''
}

async function award(r: api.ManagePaintRow) {
  const pick = picks.value[r.playerId]
  if (pick === undefined || pick === '' || !data.value) return
  busyId.value = r.playerId
  rowError.value[r.playerId] = ''
  try {
    const saved = await api.awardPaintPoints(props.leagueId, r.playerId, data.value.phase.id, pick)
    const i = data.value.players.findIndex((p) => p.playerId === r.playerId)
    data.value.players[i] = saved
    const open = new Set(reopened.value)
    open.delete(r.playerId)
    reopened.value = open
    delete picks.value[r.playerId]
    emit(
      'notice',
      `${plural(pick, 'paint point', 'paint points')} for ${r.displayName}. Their uploads for this phase are now closed.`,
    )
  } catch (e) {
    rowError.value[r.playerId] = e instanceof api.ApiError && e.message ? e.message : 'Could not save the points.'
  } finally {
    busyId.value = null
  }
}
</script>

<template>
  <section class="card" aria-labelledby="paint-title">
    <PageSkeleton v-if="loading && !data" layout="rows" :count="5" />
    <div v-else-if="error" class="error-banner" role="alert">
      {{ error }} <button type="button" class="link-button" @click="load">Retry</button>
    </div>

    <template v-else-if="data">
      <div class="card-head">
        <div>
          <h2 id="paint-title">Paint points · {{ data.phase.name }} ({{ data.phase.pointsLimit }} pts)</h2>
          <p class="muted intro">
            Up to {{ data.phase.maxPaintPoints }} per player, from their before and after photos. Awarding closes that
            player's uploads.<template v-if="data.phase.uploadsCloseAt">
              Photos can go up until {{ deadline(data.phase.uploadsCloseAt) }}.</template
            >
          </p>
        </div>
        <span v-if="summary" class="pill pill-warn">{{ summary }}</span>
      </div>

      <p v-if="upcoming" class="status-box">This phase hasn't started yet. Players can score once it does.</p>
      <p v-else-if="!rows.length" class="muted">No players in this league yet.</p>

      <ul v-else class="paint-list">
        <li v-for="r in rows" :key="r.playerId" :class="{ ready: r.state === 'ready' }">
          <RouterLink class="who" :to="{ name: 'player', params: { leagueId, playerId: r.playerId } }">
            {{ r.displayName }}
          </RouterLink>

          <div class="photos">
            <template v-for="side in ['before', 'after'] as const" :key="side">
              <button
                v-if="side === 'before' ? r.beforePhotoId : r.afterPhotoId"
                type="button"
                class="photo"
                @click="view(r, $event)"
              >
                <img
                  :src="photoUrl((side === 'before' ? r.beforePhotoId : r.afterPhotoId)!)"
                  :alt="`${r.displayName}: ${side} photo (opens larger)`"
                  loading="lazy"
                  width="64"
                  height="48"
                />
              </button>
              <span v-else class="photo missing">No {{ side }}</span>
            </template>
          </div>

          <div class="status">
            <span class="pill" :class="status(r).pill">{{ status(r).text }}</span>
            <span class="hint">{{ status(r).note }}</span>
          </div>

          <div v-if="r.state === 'ready' && !upcoming" class="score">
            <label class="visually-hidden" :for="`paint-${r.playerId}`">Paint points for {{ r.displayName }}</label>
            <select :id="`paint-${r.playerId}`" v-model="picks[r.playerId]" :disabled="busyId === r.playerId">
              <option value="">Choose…</option>
              <option v-for="n in points" :key="n" :value="n">{{ plural(n, 'point', 'points') }}</option>
            </select>
            <button
              type="button"
              class="btn btn-primary"
              :disabled="picks[r.playerId] === undefined || picks[r.playerId] === '' || busyId === r.playerId"
              @click="award(r)"
            >
              {{ busyId === r.playerId ? 'Saving…' : `Award${picks[r.playerId] === undefined || picks[r.playerId] === '' ? '' : ` ${picks[r.playerId]}`}` }}
            </button>
          </div>
          <div v-else-if="r.state === 'awarded'" class="score">
            <button type="button" class="btn" :aria-label="`Change paint points for ${r.displayName}`" @click="change(r)">
              Change
            </button>
          </div>
          <div v-else class="score" />

          <p v-if="rowError[r.playerId]" class="form-error row-error" role="alert">{{ rowError[r.playerId] }}</p>
        </li>
      </ul>
    </template>

    <div v-if="viewing" class="dialog-backdrop" @click.self="closeViewer" @keydown.esc="closeViewer">
      <div class="dialog photo-viewer" role="dialog" aria-modal="true" aria-labelledby="viewer-title">
        <div class="viewer-head">
          <h2 id="viewer-title">{{ viewing.displayName }} · {{ data?.phase.name }}</h2>
          <button ref="viewerClose" type="button" class="btn" @click="closeViewer">Close</button>
        </div>
        <div class="viewer-photos">
          <figure v-for="side in ['before', 'after'] as const" :key="side">
            <img
              v-if="side === 'before' ? viewing.beforePhotoId : viewing.afterPhotoId"
              :src="photoUrl((side === 'before' ? viewing.beforePhotoId : viewing.afterPhotoId)!)"
              :alt="`${viewing.displayName}: ${side} photo`"
            />
            <span v-else class="viewer-missing">No {{ side }} photo yet</span>
            <figcaption>{{ side === 'before' ? 'Before' : 'After' }}</figcaption>
          </figure>
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.intro {
  margin: 0.25rem 0 0;
  font-size: 0.9rem;
}

.paint-list {
  list-style: none;
  margin: 0 -1.25rem;
  padding: 0;
  border-top: 1px solid var(--border);
}

/* Desktop: one row per player in columns (name, photos, status, score); phones stack them. */
.paint-list li {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) auto minmax(0, 1.4fr) minmax(12rem, auto);
  align-items: center;
  gap: 0.5rem 1rem;
  padding: 0.75rem 1.25rem;
  border-bottom: 1px solid var(--border);
}

.paint-list li:last-child {
  border-bottom: none;
}

.paint-list li.ready {
  background: var(--highlight-bg);
}

.who {
  font-weight: 600;
  color: var(--text);
  overflow-wrap: anywhere;
}

.photos {
  display: flex;
  gap: 0.4rem;
}

.photo {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 4rem;
  height: 3rem;
  border-radius: 6px;
  overflow: hidden;
  background: var(--surface-sunken);
  border: 1px solid var(--border);
  font-size: 0.7rem;
  color: var(--text-muted);
  text-align: center;
}

.photos button.photo {
  padding: 0;
  cursor: zoom-in;
}

.photo img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.photo.missing {
  border: 1.5px dashed var(--border-strong);
  background: transparent;
}

.status {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.2rem;
}

.pill.outline {
  border: 1px solid var(--border);
  color: var(--text-muted);
}

.score {
  display: flex;
  justify-content: flex-end;
  align-items: center;
  gap: 0.5rem;
}

.score select {
  min-height: 2.75rem;
  padding: 0.4rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  font: inherit;
  font-variant-numeric: tabular-nums;
}

.row-error {
  grid-column: 1 / -1;
}

.photo-viewer {
  max-width: 64rem;
}

.viewer-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 1rem;
  margin-bottom: 0.75rem;
}

.viewer-head h2 {
  margin: 0;
}

.viewer-photos {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0.75rem;
}

.viewer-photos figure {
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
}

.viewer-photos img {
  width: 100%;
  max-height: 70vh;
  object-fit: contain;
  border-radius: 8px;
  background: var(--surface-sunken);
}

.viewer-missing {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 12rem;
  border: 1.5px dashed var(--border-strong);
  border-radius: 8px;
  color: var(--text-muted);
}

.viewer-photos figcaption {
  font-size: 0.85rem;
  font-weight: 600;
  color: var(--text-muted);
}

@media (max-width: 720px) {
  .paint-list li {
    grid-template-columns: minmax(0, 1fr) auto;
  }

  .photos {
    grid-column: 1 / -1;
    grid-row: 2;
  }

  .status {
    grid-column: 2;
    grid-row: 1;
    align-items: flex-end;
    text-align: right;
  }

  .score {
    grid-column: 1 / -1;
    justify-content: space-between;
  }

  .score:empty {
    display: none;
  }

  .photo {
    width: 4.5rem;
    height: 3.4rem;
  }

  .viewer-photos {
    grid-template-columns: minmax(0, 1fr);
  }

  .viewer-photos img {
    max-height: 36vh;
  }
}
</style>
