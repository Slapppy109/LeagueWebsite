<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import {
  ApiError,
  MAX_PHOTO_BYTES,
  uploadPaintPhoto,
  type LeagueDetail,
  type PaintPhase,
  type PlayerSummary,
} from '@/api/client'
import { deadline, shortDate } from '@/utils/format'

// Before/after painting photos per phase. Only the owner can upload, and only for the active phase.
const props = defineProps<{
  league: LeagueDetail
  painting: PaintPhase[]
  summary: PlayerSummary
}>()
const emit = defineEmits<{ changed: [] }>()

const ACCEPT = 'image/jpeg,image/png,image/webp'

const upcoming = computed(() =>
  props.league.phases
    .filter((p) => p.status === 'Upcoming')
    .sort((a, b) => a.phaseNumber - b.phaseNumber),
)

// "Phases 3 and 4 (1500 and 2000 pts) open later. You'll be asked for a before photo when each starts."
const upcomingText = computed(() => {
  const list = upcoming.value
  if (!list.length) return ''
  const join = (xs: string[]) =>
    xs.length === 1 ? xs[0] : `${xs.slice(0, -1).join(', ')} and ${xs.at(-1)}`
  const names = join(list.map((p) => String(p.phaseNumber)))
  const pts = join(list.map((p) => String(p.pointsLimit)))
  return list.length === 1
    ? `Phase ${names} (${pts} pts) opens later. You'll be asked for a before photo when it starts.`
    : `Phases ${names} (${pts} pts) open later. You'll be asked for a before photo when each starts.`
})

// Only leagues with phases have painting (PlayerView hides this tab otherwise).
const phaseLabel = (p: PaintPhase) => p.name

// Uploads close at the phase's deadline. The API says canUpload when the page loads; a page left open past the
// deadline closes them itself (the API refuses late uploads either way).
const now = ref(Date.now())
const clock = window.setInterval(() => (now.value = Date.now()), 30_000)
onBeforeUnmount(() => window.clearInterval(clock))
const closed = (p: PaintPhase) =>
  p.uploadsCloseAt != null && now.value > Date.parse(p.uploadsCloseAt)
const canUpload = (p: PaintPhase) => p.canUpload && !closed(p)

const input = ref<HTMLInputElement | null>(null)
const target = ref<{ phaseId: number; slot: 'before' | 'after' } | null>(null)
const busy = ref(false)
const error = ref<{ phaseId: number; text: string } | null>(null)

function choose(phaseId: number, slot: 'before' | 'after') {
  target.value = { phaseId, slot }
  error.value = null
  input.value?.click()
}

async function onFile(event: Event) {
  const el = event.target as HTMLInputElement
  const file = el.files?.[0]
  el.value = '' // allow picking the same file again
  if (!file || !target.value) return
  const { phaseId, slot } = target.value
  if (!ACCEPT.split(',').includes(file.type)) {
    error.value = { phaseId, text: 'Choose a JPEG, PNG or WebP photo.' }
    return
  }
  if (file.size > MAX_PHOTO_BYTES) {
    error.value = { phaseId, text: 'Photos can be at most 10 MB.' }
    return
  }
  busy.value = true
  try {
    await uploadPaintPhoto(props.league.id, phaseId, slot, file)
    emit('changed')
  } catch (e) {
    error.value = { phaseId, text: e instanceof ApiError ? e.message : 'Upload failed. Try again.' }
  } finally {
    busy.value = false
  }
}

function statusPill(p: PaintPhase) {
  if (p.pointsAwarded != null)
    return { text: `${p.pointsAwarded} / ${p.maxPoints} points`, pill: 'pill-win' }
  return { text: p.paintStatus, pill: p.status === 'Active' ? 'pill-warn' : 'pill-draw' }
  // ("Before photo needed" / "In progress" / "Awaiting review" in the active phase all show as warnings.)
}
</script>

<template>
  <div>
    <p class="muted intro">
      Up to {{ summary.currentPhase?.maxPaintPoints ?? 3 }} paint points per phase, confirmed by a
      league manager at the end of the phase. {{ summary.atAGlance.paintPointsEarned }} of
      {{ summary.atAGlance.paintPointsMax }} earned so far.
    </p>

    <input
      ref="input"
      type="file"
      :accept="ACCEPT"
      class="visually-hidden"
      tabindex="-1"
      aria-hidden="true"
      @change="onFile"
    />

    <div class="grid">
      <section v-for="p in painting" :key="p.phaseId" class="card">
        <div class="card-head">
          <h2>{{ p.name }} · {{ p.pointsLimit }} pts</h2>
          <span class="pill" :class="statusPill(p).pill">{{ statusPill(p).text }}</span>
        </div>

        <div v-if="canUpload(p) && !p.before" class="start-here" role="note">
          <strong>Start here: upload your before photo.</strong>
          Take a photo of your army as it is now, at the start of {{ phaseLabel(p) }}. The after
          photo can be added once the before photo is in.
        </div>

        <div class="photos">
          <figure class="photo">
            <img
              v-if="p.before"
              :src="p.before.url"
              :alt="`Before photo, ${phaseLabel(p)}`"
              loading="lazy"
            />
            <div v-else class="empty-photo" :class="{ due: p.status === 'Active' }">
              {{ p.status === 'Active' ? 'Before photo needed' : 'No before photo' }}
            </div>
            <figcaption>
              Before<template v-if="p.before"> · {{ shortDate(p.before.uploadedAt) }}</template>
            </figcaption>
          </figure>
          <figure class="photo">
            <img
              v-if="p.after"
              :src="p.after.url"
              :alt="`After photo, ${phaseLabel(p)}`"
              loading="lazy"
            />
            <div v-else class="empty-photo">
              {{
                p.status !== 'Active'
                  ? 'No after photo'
                  : p.before
                    ? 'After photo due at the end of the phase'
                    : 'Add the before photo first'
              }}
            </div>
            <figcaption>
              After<template v-if="p.after"> · {{ shortDate(p.after.uploadedAt) }}</template>
            </figcaption>
          </figure>
        </div>

        <p v-if="p.pointsAwarded != null && p.notes" class="muted note">"{{ p.notes }}"</p>

        <div v-if="canUpload(p)" class="btn-row upload">
          <button
            type="button"
            class="btn"
            :class="{ 'btn-primary': !p.before }"
            :disabled="busy"
            @click="choose(p.phaseId, 'before')"
          >
            {{ p.before ? 'Replace before photo' : 'Upload before photo' }}
          </button>
          <button
            v-if="p.before"
            type="button"
            class="btn"
            :class="{ 'btn-primary': !p.after }"
            :disabled="busy"
            @click="choose(p.phaseId, 'after')"
          >
            {{ p.after ? 'Replace after photo' : 'Upload after photo' }}
          </button>
          <span v-if="busy && target?.phaseId === p.phaseId" class="muted small" role="status"
            >Uploading…</span
          >
        </div>
        <p v-if="error?.phaseId === p.phaseId" class="form-error" role="alert">{{ error.text }}</p>
        <p v-if="canUpload(p)" class="hint">
          JPEG, PNG or WebP, up to 10 MB.<template v-if="p.uploadsCloseAt">
            Uploads close {{ deadline(p.uploadsCloseAt) }}.</template
          >
        </p>
        <!-- The page was open when the phase ended: say why the buttons went away. -->
        <p v-else-if="p.canUpload && closed(p)" class="hint">
          Uploads closed {{ deadline(p.uploadsCloseAt!) }}, at the end of {{ phaseLabel(p) }}.
        </p>
      </section>
    </div>
    <!-- Phases that haven't started share one line instead of a card each. -->
    <p v-if="upcoming.length" class="muted upcoming">{{ upcomingText }}</p>
  </div>
</template>

<style scoped>
.intro {
  margin: 0 0 0.75rem;
  font-size: 0.9rem;
}

.grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(100%, 22rem), 1fr));
  gap: 1rem;
  align-items: start;
}

.photos {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 0.6rem;
}

.photo {
  margin: 0;
}

.photo img,
.empty-photo {
  display: block;
  width: 100%;
  aspect-ratio: 4 / 3;
  border-radius: 8px;
  object-fit: cover;
}

.start-here {
  margin-bottom: 0.875rem;
  padding: 0.75rem 0.875rem;
  border-radius: 8px;
  border-left: 4px solid var(--primary-accent);
  background: var(--accent-soft);
  font-size: 0.9rem;
}

.start-here strong {
  display: block;
}

.empty-photo.due {
  border-color: var(--primary-accent);
  color: var(--text);
  font-weight: 600;
}

.empty-photo {
  display: flex;
  align-items: center;
  justify-content: center;
  text-align: center;
  padding: 0.5rem;
  box-sizing: border-box;
  border: 1px dashed var(--border-strong);
  color: var(--text-muted);
  font-size: 0.8rem;
}

figcaption {
  margin-top: 0.3rem;
  font-size: 0.8rem;
  color: var(--text-muted);
}

.note {
  margin: 0.75rem 0 0;
  font-size: 0.9rem;
}

.upload {
  margin-top: 0.875rem;
}

.hint {
  margin-top: 0.4rem;
}

.form-error {
  margin-top: 0.5rem;
}

.upcoming {
  margin: 1rem 0 0;
  font-size: 0.9rem;
}

.small {
  font-size: 0.85rem;
}

/* Phones: the upload buttons share the full width instead of stacking at different sizes. */
@media (max-width: 560px) {
  .upload .btn {
    flex: 1 1 100%;
  }
}
</style>
