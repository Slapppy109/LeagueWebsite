<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { ApiError, type NotificationItem } from '@/api/client'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'
import { dateTime, relativeDay } from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'

// Bell in the header: red dot while anything needs attention, drop-down list on click.
const store = useNotificationsStore()
const auth = useAuthStore()

/** Your own Painting tab in the notification's league. */
const paintingLink = (item: NotificationItem) => ({
  name: 'player',
  params: { leagueId: item.leagueId, playerId: auth.user?.playerId ?? 0 },
  query: { tab: 'painting' },
})
const route = useRoute()

const open = ref(false)
const root = ref<HTMLElement | null>(null)
const button = ref<HTMLButtonElement | null>(null)
const notice = ref('')
const failure = ref('')
const busyId = ref<number | null>(null)
const disputingId = ref<number | null>(null)
const disputeReason = ref('')

const label = computed(() =>
  store.hasAny ? `Notifications, ${store.items.length} to address` : 'Notifications, none',
)
const summary = computed(() => {
  const parts: string[] = []
  if (store.actionCount)
    parts.push(`${store.actionCount} need${store.actionCount === 1 ? 's' : ''} action`)
  if (store.unreadCount) parts.push(`${store.unreadCount} to read`)
  return parts.join(' · ')
})

function toggle() {
  open.value = !open.value
  notice.value = ''
  failure.value = ''
  disputingId.value = null
  if (open.value) void store.refresh()
}

function close(returnFocus = false) {
  if (!open.value) return
  open.value = false
  disputingId.value = null
  if (returnFocus) button.value?.focus()
}

// composedPath, not contains(target): a button that swaps itself out (Dispute, Decline, Cancel) is gone from the
// panel by the time the click reaches the document, which would read as a click outside.
function onDocumentClick(event: MouseEvent) {
  if (open.value && root.value && !event.composedPath().includes(root.value)) close()
}

// Escape closes it even when focus has left the panel (e.g. the clicked item was removed).
function onDocumentKey(event: KeyboardEvent) {
  if (event.key === 'Escape') close(true)
}

onMounted(() => {
  document.addEventListener('click', onDocumentClick)
  document.addEventListener('keydown', onDocumentKey)
})
onBeforeUnmount(() => {
  document.removeEventListener('click', onDocumentClick)
  document.removeEventListener('keydown', onDocumentKey)
})
watch(
  () => route.fullPath,
  () => close(),
)

async function run(item: NotificationItem, action: () => Promise<void>, done: string) {
  busyId.value = item.id
  failure.value = ''
  try {
    await action()
    if (done || !notice.value) notice.value = done
    disputingId.value = null
  } catch (e) {
    failure.value = e instanceof ApiError ? e.message : 'Something went wrong. Try again.'
    void store.refresh()
  } finally {
    busyId.value = null
  }
}

const confirmLabel = (item: NotificationItem) =>
  item.type === 'MatchNoShowReported' ? 'Confirm no-show' : 'Confirm result'

function confirm(item: NotificationItem) {
  const done =
    item.type === 'MatchNoShowReported'
      ? 'No-show confirmed. Your roster is unlocked.'
      : 'Result confirmed. League points and Elo are updated.'
  void run(item, () => store.confirm(item), done)
}

function startDispute(item: NotificationItem) {
  disputingId.value = item.id
  disputeReason.value = ''
}

function sendDispute(item: NotificationItem) {
  void run(
    item,
    () => store.dispute(item, disputeReason.value),
    'Disputed. A league manager has been asked to settle it.',
  )
}

function ignore(item: NotificationItem) {
  void run(
    item,
    () => store.ignore(item),
    'Ignored. You can still upload a before photo from your Painting tab.',
  )
}

// League invites: Join league, or Decline (asks once more, right in the item).
const decliningId = ref<number | null>(null)

function joinLeague(item: NotificationItem) {
  void run(
    item,
    async () => {
      const joined = await store.joinLeague(item.inviteId!)
      await auth.reload()
      notice.value = `You've joined ${joined.leagueName}. You start at the league's starting Elo; add a roster to get going.`
    },
    '',
  )
}

function declineLeague(item: NotificationItem) {
  void run(
    item,
    async () => {
      await store.declineLeague(item.inviteId!)
      decliningId.value = null
    },
    `You declined the invite to ${item.leagueName}.`,
  )
}

function markRead(item: NotificationItem) {
  void run(item, () => store.markRead(item), '')
}
</script>

<template>
  <div ref="root" class="bell">
    <button
      ref="button"
      type="button"
      class="bell-button"
      :class="{ open }"
      aria-haspopup="true"
      :aria-expanded="open"
      aria-controls="notification-panel"
      :aria-label="label"
      @click="toggle"
    >
      <svg viewBox="0 0 20 20" aria-hidden="true">
        <path d="M5 8a5 5 0 0 1 10 0c0 4.5 1.8 6 1.8 6H3.2S5 12.5 5 8z" />
        <path d="M8.3 17a1.9 1.9 0 0 0 3.4 0" />
      </svg>
      <span v-if="store.hasAny" class="dot" aria-hidden="true"></span>
    </button>

    <div v-if="open" id="notification-panel" class="panel" role="region" aria-label="Notifications">
      <div class="panel-head">
        <h2>Notifications</h2>
        <span class="summary">{{ summary }}</span>
      </div>

      <div v-if="notice" class="notice" role="status">{{ notice }}</div>
      <div v-if="failure" class="failure" role="alert">{{ failure }}</div>

      <PageSkeleton v-if="!store.loaded" layout="rows" :count="2" class="bell-loading" />
      <p v-else-if="store.error && !store.hasAny" class="empty">{{ store.error }}</p>
      <p v-else-if="!store.hasAny" class="empty">You're all caught up.</p>

      <ul v-else class="list">
        <li v-for="item in store.items" :key="item.id">
          <div class="meta">
            <span class="chip" :class="item.kind === 'Action' ? 'chip-action' : 'chip-update'">
              {{
                item.canAnswerInvite
                  ? 'League invite'
                  : item.kind === 'Action'
                    ? 'Action needed'
                    : 'Update'
              }}
            </span>
            <span class="when">{{ relativeDay(item.createdAt) }}</span>
          </div>
          <p class="title">{{ item.title }}</p>
          <p class="message">{{ item.message }}</p>
          <p v-if="item.autoConfirmsAt" class="message">
            Confirms automatically on {{ dateTime(item.autoConfirmsAt) }} unless you dispute it.
          </p>

          <div v-if="disputingId === item.id" class="dispute">
            <label :for="`dispute-${item.id}`"
              >What's wrong with it? <span class="muted">(optional)</span></label
            >
            <textarea
              :id="`dispute-${item.id}`"
              v-model="disputeReason"
              rows="2"
              maxlength="500"
            ></textarea>
            <div class="actions">
              <button
                type="button"
                class="btn primary"
                :disabled="busyId === item.id"
                @click="sendDispute(item)"
              >
                Send dispute
              </button>
              <button type="button" class="btn" @click="disputingId = null">Cancel</button>
            </div>
          </div>

          <div v-else class="actions">
            <template v-if="item.uploadBeforePhoto">
              <RouterLink :to="paintingLink(item)" class="btn primary" @click="close()">
                Upload before photo
              </RouterLink>
              <button
                v-if="item.canIgnore"
                type="button"
                class="btn"
                :disabled="busyId === item.id"
                @click="ignore(item)"
              >
                Ignore
              </button>
            </template>
            <template v-else-if="item.canAnswerInvite && decliningId === item.id">
              <span class="small">Decline this invite? The manager will see that you said no.</span>
              <button
                type="button"
                class="btn primary"
                :disabled="busyId === item.id"
                @click="declineLeague(item)"
              >
                Yes, decline
              </button>
              <button type="button" class="btn" @click="decliningId = null">Go back</button>
            </template>
            <template v-else-if="item.canAnswerInvite">
              <button
                type="button"
                class="btn primary"
                :disabled="busyId === item.id"
                @click="joinLeague(item)"
              >
                Join league
              </button>
              <button type="button" class="btn" @click="decliningId = item.id">Decline</button>
            </template>
            <template v-else-if="item.kind === 'Action'">
              <button
                v-if="item.canConfirm"
                type="button"
                class="btn primary"
                :disabled="busyId === item.id"
                @click="confirm(item)"
              >
                {{ confirmLabel(item) }}
              </button>
              <button v-if="item.canDispute" type="button" class="btn" @click="startDispute(item)">
                Dispute
              </button>
              <span v-if="!item.canConfirm && !item.canDispute" class="muted small">
                Waiting for a league manager to settle it.
              </span>
            </template>
            <button
              v-else
              type="button"
              class="btn"
              :disabled="busyId === item.id"
              @click="markRead(item)"
            >
              Mark as read
            </button>
          </div>
        </li>
      </ul>
    </div>
  </div>
</template>

<style scoped>
.bell {
  position: relative;
  display: flex;
}

.bell-button {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 2.5rem;
  height: 2.5rem;
  padding: 0;
  border-radius: 999px;
  border: 1px solid var(--header-control-border);
  background: transparent;
  color: var(--header-text);
  cursor: pointer;
}

.bell-button:hover,
.bell-button.open {
  background: var(--header-control-active-bg);
  border-color: var(--accent);
}

.bell-button svg {
  width: 1.15rem;
  height: 1.15rem;
  fill: none;
  stroke: currentColor;
  stroke-width: 1.7;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.dot {
  position: absolute;
  top: 0.35rem;
  right: 0.4rem;
  width: 0.625rem;
  height: 0.625rem;
  border-radius: 50%;
  background: var(--alert-dot);
  box-shadow: 0 0 0 2px var(--header-bg);
}

.panel {
  position: absolute;
  top: calc(100% + 0.75rem);
  right: 0;
  z-index: 40;
  width: 25rem;
  max-width: calc(100vw - 1rem);
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border);
  border-radius: 12px;
  box-shadow: var(--shadow-pop);
  font-size: 0.875rem;
  line-height: 1.45;
  text-align: left;
  overflow: hidden;
}

.panel-head {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 0.75rem;
  padding: 0.875rem 1rem 0.75rem;
}

.panel-head h2 {
  margin: 0;
  font-size: 1.15rem;
}

.summary,
.when,
.muted {
  color: var(--text-muted);
}

.summary {
  font-size: 0.8rem;
}

.notice,
.failure {
  margin: 0 1rem 0.75rem;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  font-size: 0.8rem;
}

.notice {
  background: var(--info-bg);
  border: 1px solid var(--info-border);
  color: var(--info-text);
}

.failure {
  background: var(--error-bg);
  border: 1px solid var(--error-border);
  color: var(--error-text);
}

.empty {
  margin: 0;
  padding: 1.25rem 1rem 1.4rem;
  border-top: 1px solid var(--border);
  color: var(--text-muted);
  text-align: center;
}

/* Placeholder rows while the list loads, inset like the real items */
.bell-loading {
  padding: 0.25rem 1rem;
  border-top: 1px solid var(--border);
}

.list {
  list-style: none;
  margin: 0;
  padding: 0;
  max-height: min(30rem, 70vh);
  overflow-y: auto;
}

.list li {
  padding: 0.875rem 1rem;
  border-top: 1px solid var(--border);
}

.meta {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  margin-bottom: 0.25rem;
}

.chip {
  border-radius: 999px;
  padding: 0.05rem 0.5rem;
  font-size: 0.75rem;
  font-weight: 600;
}

.chip-action {
  background: var(--status-used-bg);
  color: var(--status-used-text);
}

.chip-update {
  background: var(--status-active-bg);
  color: var(--status-active-text);
}

.when {
  font-size: 0.75rem;
}

.title {
  margin: 0;
  font-weight: 600;
}

.message {
  margin: 0.15rem 0 0;
  color: var(--text-muted);
}

.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
  margin-top: 0.625rem;
}

.btn {
  min-height: 2.5rem;
  padding: 0.5rem 0.875rem;
  border-radius: 8px;
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text);
  font: inherit;
  font-weight: 600;
  cursor: pointer;
}

.btn {
  display: inline-flex;
  align-items: center;
  text-decoration: none;
}

.btn.primary {
  background: var(--primary);
  border-color: var(--primary);
  color: var(--text-on-dark);
}

.btn.primary:hover:not(:disabled) {
  background: var(--primary-hover);
}

.btn:disabled {
  opacity: 0.6;
  cursor: default;
}

.small {
  font-size: 0.8rem;
}

.dispute {
  margin-top: 0.625rem;
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
}

.dispute label {
  font-weight: 600;
  font-size: 0.8rem;
}

.dispute textarea {
  font: inherit;
  padding: 0.4rem 0.5rem;
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  background: var(--surface);
  color: var(--text);
  resize: vertical;
}

@media (max-width: 720px) {
  .bell {
    position: static;
  }

  /* Full width under the header on phones. */
  .panel {
    top: calc(100% + 0.25rem);
    left: 0.5rem;
    right: 0.5rem;
    width: auto;
    max-width: none;
  }
}
</style>
