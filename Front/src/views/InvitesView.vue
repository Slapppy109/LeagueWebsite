<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'
import { shortDate } from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'

// League managers (and admins) send one-use invite links and keep track of them here.
// Only the code's hash is stored, so a link is shown once: right after it is created or replaced.
const auth = useAuthStore()
const leagueStore = useLeagueStore()
const route = useRoute()

const NO_LEAGUE = 0 // admins can invite someone without putting them in a league
const EXPIRY_CHOICES = [3, 7, 14, 30]
const FILTERS = ['All', 'Waiting', 'Joined', 'Expired'] as const
const TOTALS = ['Waiting', 'Joined', 'Expired'] as const
type Filter = (typeof FILTERS)[number]
const LABEL: Record<api.InviteStatus, string> = {
  Pending: 'Waiting',
  Accepted: 'Joined',
  Expired: 'Expired',
  Revoked: 'Revoked',
  Declined: 'Declined',
}
const PILL: Record<api.InviteStatus, string> = {
  Pending: 'pill-warn',
  Accepted: 'pill-win',
  Expired: 'pill-draw',
  Revoked: 'pill-draw',
  Declined: 'pill-draw',
}

const options = ref<api.InviteOptions | null>(null)
const invites = ref<api.InviteSummary[]>([])
const loading = ref(true)
const loadError = ref('')

// ---- Which league ----
// Chosen with the site's league selector, limited to the leagues you can invite to (admins: every league, plus "No
// league"). ?league= in the address wins; otherwise the latest active league you're part of that you can invite to.
const mine = ref<api.MyLeagues | null>(null)
const allowedIds = computed(() => options.value?.leagues.map((l) => l.id) ?? [])
const noLeagueChoice = computed(() =>
  options.value?.canInviteWithoutLeague
    ? { id: NO_LEAGUE, name: 'No league', sub: 'Site access only' }
    : null,
)
const newest = <T extends { startDate: string | null }>(list: T[]) =>
  [...list].sort((a, b) => (b.startDate ?? '').localeCompare(a.startDate ?? ''))[0]
const defaultLeagueId = computed(() => {
  const o = options.value
  if (!o) return null
  const allowed = new Set(allowedIds.value)
  const playing = (mine.value?.active ?? []).filter((l) => allowed.has(l.leagueId))
  const managed = (mine.value?.managed ?? []).filter(
    (l) => allowed.has(l.leagueId) && l.status !== 'Finished',
  )
  const pick =
    newest(playing.filter((l) => l.status === 'Active')) ??
    newest(managed.filter((l) => l.status === 'Active')) ??
    newest(playing) ??
    newest(managed)
  if (pick) return pick.leagueId
  const rank = (s: api.LeagueStatus) => (s === 'Active' ? 0 : s === 'Draft' ? 1 : 2)
  const first = [...o.leagues].sort((a, b) => rank(a.status) - rank(b.status))[0]
  return first?.id ?? (o.canInviteWithoutLeague ? NO_LEAGUE : null)
})
const leagueId = computed(() => {
  const raw = route.query.league
  const asked = Number(raw)
  if (typeof raw === 'string' && raw !== '') {
    if (allowedIds.value.includes(asked)) return asked
    if (asked === NO_LEAGUE && options.value?.canInviteWithoutLeague) return NO_LEAGUE
  }
  return defaultLeagueId.value
})
const isManagerHere = computed(
  () => !!auth.user?.leagues.some((l) => l.leagueId === leagueId.value && l.role === 'Manager'),
)
const roleText = computed(() =>
  isManagerHere.value ? "You're a league manager here" : "You're a site admin",
)

onMounted(async () => {
  if (!auth.canInvite) {
    loading.value = false
    return
  }
  try {
    // Both before choosing a league, so the default is right the first time.
    const [o, m] = await Promise.all([api.getInviteOptions(), api.getMyLeagues()])
    mine.value = m
    options.value = o
    if (leagueId.value === null) loading.value = false
  } catch (e) {
    loadError.value = message(e, 'Could not load your leagues.')
    loading.value = false
  }
})

async function loadInvites() {
  if (leagueId.value === null) return
  invites.value = await api.getInvites(leagueId.value)
}

watch(leagueId, async (id) => {
  // A league picked here becomes the selected league for the rest of the site too.
  if (id !== null && id !== NO_LEAGUE && route.query.league !== undefined) leagueStore.select(id)
  if (id === null) {
    loading.value = false
    return
  }
  loading.value = true
  loadError.value = ''
  created.value = null
  candidates.value = null
  invitedPlayerId.value = null
  try {
    await loadInvites()
    if (mode.value === 'player') await loadCandidates()
  } catch (e) {
    loadError.value = message(e, 'Could not load the invites.')
  } finally {
    loading.value = false
  }
})

function message(e: unknown, fallback: string) {
  return e instanceof api.ApiError && e.message ? e.message : fallback
}

// ---- Create ----
// "link": a one-use link to send by text/email/Discord. "player": straight to someone who already has an account.
const mode = ref<'link' | 'player'>('link')
const candidates = ref<api.InviteCandidate[] | null>(null)
const invitedPlayerId = ref<number | null>(null)
const canInviteDirectly = computed(() => leagueId.value !== null && leagueId.value !== NO_LEAGUE)

async function loadCandidates() {
  if (!canInviteDirectly.value || leagueId.value === null) return
  try {
    candidates.value = await api.getInviteCandidates(leagueId.value)
  } catch (e) {
    candidates.value = []
    createError.value = message(e, 'Could not load the players.')
  }
}

async function pickMode(m: 'link' | 'player') {
  mode.value = m
  createError.value = ''
  if (m === 'player' && candidates.value === null) await loadCandidates()
}

const note = ref('')
const expiresInDays = ref(7)
const creating = ref(false)
const createError = ref('')

// The link panel: shown once after "Create invite link" or "New link".
const created = ref<api.CreatedInvite | null>(null)
const createdTitle = ref('')
const copied = ref(false)
const linkPanel = ref<HTMLElement | null>(null)
const linkBox = ref<HTMLElement | null>(null)
const link = computed(() =>
  created.value?.code
    ? `${window.location.origin}/register?code=${encodeURIComponent(created.value.code)}`
    : '',
)

async function showLink(invite: api.CreatedInvite, title: string) {
  created.value = invite
  createdTitle.value = title
  copied.value = false
  await nextTick()
  linkPanel.value?.scrollIntoView({ block: 'nearest', behavior: 'smooth' })
}

async function create() {
  if (leagueId.value === null) return
  const direct = mode.value === 'player'
  if (direct && invitedPlayerId.value === null) {
    createError.value = 'Pick the player to invite.'
    return
  }
  creating.value = true
  createError.value = ''
  try {
    const invite = await api.createInvite(
      leagueId.value === NO_LEAGUE ? null : leagueId.value,
      expiresInDays.value,
      note.value,
      direct ? invitedPlayerId.value : null,
    )
    await showLink(
      invite,
      invite.invitedPlayerName
        ? `Invite sent to ${invite.invitedPlayerName}`
        : invite.note
          ? `Invite link ready for “${invite.note}”`
          : 'Invite link ready',
    )
    note.value = ''
    invitedPlayerId.value = null
    await loadInvites()
    if (direct) await loadCandidates()
  } catch (e) {
    createError.value = message(e, 'Could not create the invite.')
  } finally {
    creating.value = false
  }
}

async function copyLink() {
  try {
    await navigator.clipboard.writeText(link.value)
  } catch {
    // The clipboard API needs https (or localhost). On a plain-http home server, copy the selected text instead.
    const box = linkBox.value
    if (!box) return
    const range = document.createRange()
    range.selectNodeContents(box)
    const selection = window.getSelection()
    selection?.removeAllRanges()
    selection?.addRange(range)
    if (!document.execCommand('copy')) return // the link stays selected so it can be copied by hand
    selection?.removeAllRanges()
  }
  copied.value = true
}

// ---- List ----
const filter = ref<Filter>('All')
const matches = (i: api.InviteSummary, f: Filter) =>
  f === 'All' ||
  (f === 'Waiting' && i.status === 'Pending') ||
  (f === 'Joined' && i.status === 'Accepted') ||
  (f === 'Expired' && (i.status === 'Expired' || i.status === 'Revoked' || i.status === 'Declined'))
const shown = computed(() => invites.value.filter((i) => matches(i, filter.value)))
const countFor = (f: Filter) => invites.value.filter((i) => matches(i, f)).length

const title = (i: api.InviteSummary) =>
  i.note ||
  (i.invitedPlayerName ? `For ${i.invitedPlayerName}` : `Link created ${shortDate(i.createdAt)}`)
function expiresText(iso: string) {
  const days = Math.ceil((new Date(iso).getTime() - Date.now()) / 86_400_000)
  return days <= 1 ? 'Expires within a day' : `Expires in ${days} days`
}
function detail(i: api.InviteSummary) {
  if (i.status === 'Pending')
    return i.invitedPlayerName
      ? `Sent to ${i.invitedPlayerName} · ${expiresText(i.expiresAt).toLowerCase()}`
      : expiresText(i.expiresAt)
  if (i.status === 'Declined')
    return `${i.invitedPlayerName ?? 'The player'} declined ${shortDate(i.declinedAt)}`
  if (i.status === 'Expired') return `Expired ${shortDate(i.expiresAt)}`
  if (i.status === 'Revoked')
    return i.replacedByInviteId
      ? `Replaced by a new link ${shortDate(i.revokedAt)}`
      : `Revoked ${shortDate(i.revokedAt)}`
  return ''
}
const playerLink = (i: api.InviteSummary) =>
  i.leagueId && i.usedByPlayerId
    ? { name: 'player', params: { leagueId: i.leagueId, playerId: i.usedByPlayerId } }
    : null

// Desktop shows a table; phones a stacked list.
const phoneQuery = window.matchMedia('(max-width: 640px)')
const isPhone = ref(phoneQuery.matches)
const onPhoneChange = (e: MediaQueryListEvent) => (isPhone.value = e.matches)
phoneQuery.addEventListener('change', onPhoneChange)
onBeforeUnmount(() => phoneQuery.removeEventListener('change', onPhoneChange))

// ---- Confirm dialogs ----
const dialog = ref<{ kind: 'regenerate' | 'revoke'; invite: api.InviteSummary } | null>(null)
const dialogBusy = ref(false)
const dialogError = ref('')
const confirmButton = ref<HTMLButtonElement | null>(null)
let returnFocus: HTMLElement | null = null

async function openDialog(kind: 'regenerate' | 'revoke', invite: api.InviteSummary) {
  returnFocus = document.activeElement as HTMLElement | null
  dialog.value = { kind, invite }
  dialogError.value = ''
  await nextTick()
  confirmButton.value?.focus()
}
function closeDialog() {
  if (dialogBusy.value) return
  dialog.value = null
  returnFocus?.focus()
}
const dialogName = computed(() => (dialog.value ? title(dialog.value.invite) : ''))

async function confirmDialog() {
  const d = dialog.value
  if (!d) return
  dialogBusy.value = true
  dialogError.value = ''
  try {
    if (d.kind === 'revoke') {
      await api.revokeInvite(d.invite.id)
    } else {
      const invite = await api.regenerateInvite(d.invite.id)
      await showLink(invite, `New link ready for “${title(d.invite)}”`)
    }
    dialog.value = null
    await loadInvites()
  } catch (e) {
    dialogError.value = message(e, 'Something went wrong. Try again.')
    await loadInvites().catch(() => {})
  } finally {
    dialogBusy.value = false
  }
}
</script>

<template>
  <div class="invites-page">
    <div class="top">
      <div class="title">
        <h1>Invites</h1>
        <p v-if="auth.canInvite && leagueId !== null" class="muted league-line">{{ roleText }}</p>
      </div>
      <LeagueSelector
        v-if="auth.canInvite && leagueId !== null && mine"
        :mine="mine"
        :current-id="leagueId"
        route-name="invites"
        :allowed="allowedIds"
        :extra="noLeagueChoice"
      />
    </div>

    <section v-if="!auth.canInvite" class="card no-access">
      <svg
        aria-hidden="true"
        width="32"
        height="32"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="1.8"
        stroke-linecap="round"
        stroke-linejoin="round"
      >
        <rect x="5" y="11" width="14" height="10" rx="2" />
        <path d="M8 11V8a4 4 0 0 1 8 0v3" />
      </svg>
      <h2>Only league managers can send invites</h2>
      <p class="muted">Ask your league manager if you'd like to bring someone into the league.</p>
      <RouterLink to="/leagues" class="btn">Back to My leagues</RouterLink>
    </section>

    <template v-else>
      <div v-if="loadError" class="error-banner" role="alert">{{ loadError }}</div>
      <PageSkeleton v-else-if="!options" layout="invites" />
      <p v-else-if="!loading && leagueId === null" class="card muted">
        You don't manage a league yet.
      </p>

      <template v-if="leagueId !== null">
        <section class="card create" aria-labelledby="create-title">
          <h2 id="create-title">Invite a player</h2>
          <div
            v-if="canInviteDirectly"
            class="segmented mode"
            role="group"
            aria-label="How to invite"
          >
            <button type="button" :aria-pressed="mode === 'link'" @click="pickMode('link')">
              Send a link
            </button>
            <button type="button" :aria-pressed="mode === 'player'" @click="pickMode('player')">
              Invite someone with an account
            </button>
          </div>
          <p class="muted intro">
            <template v-if="mode === 'link'">
              Each link works once. Send it to one person by text, email or Discord.
            </template>
            <template v-else>
              For players you already know from your other leagues. They get it in their
              notifications and on My leagues, and join with one click.
            </template>
          </p>
          <form class="create-row" @submit.prevent="create">
            <div v-if="mode === 'player'" class="form-field note-field">
              <label for="invite-player">Player</label>
              <select
                id="invite-player"
                v-model="invitedPlayerId"
                :disabled="candidates === null || candidates.length === 0"
              >
                <option :value="null" disabled>
                  {{
                    candidates === null
                      ? 'Loading…'
                      : candidates.length
                        ? 'Choose a player'
                        : 'No one to invite: everyone you know is in this league'
                  }}
                </option>
                <option v-for="c in candidates ?? []" :key="c.playerId" :value="c.playerId">
                  {{ c.displayName }}{{ c.sharedLeagues ? ` · ${c.sharedLeagues}` : '' }}
                </option>
              </select>
            </div>
            <div v-else class="form-field note-field">
              <label for="invite-note">
                Who is it for? <span class="optional">(optional, only managers see it)</span>
              </label>
              <input
                id="invite-note"
                v-model="note"
                type="text"
                :maxlength="api.INVITE_NOTE_MAX"
                placeholder="e.g. Dana from the Thursday group"
                autocomplete="off"
              />
            </div>
            <div class="expiry" role="group" aria-labelledby="expiry-label">
              <span id="expiry-label" class="field-label">{{
                mode === 'link' ? 'Link expires in' : 'Invite expires in'
              }}</span>
              <span class="segmented">
                <button
                  v-for="d in EXPIRY_CHOICES"
                  :key="d"
                  type="button"
                  :aria-pressed="expiresInDays === d"
                  @click="expiresInDays = d"
                >
                  {{ d }} days
                </button>
              </span>
            </div>
            <button type="submit" class="btn btn-primary" :disabled="creating">
              {{ creating ? 'Sending…' : mode === 'link' ? 'Create invite link' : 'Send invite' }}
            </button>
          </form>
          <p v-if="createError" class="form-error" role="alert">{{ createError }}</p>

          <div v-if="created" ref="linkPanel" class="link-panel" role="status">
            <div class="link-title">{{ createdTitle }}</div>
            <div v-if="!created.code" class="link-note">
              They'll see it in their notifications and on My leagues. Expires
              {{ shortDate(created.expiresAt) }}.
            </div>
            <div v-else class="link-note">
              Copy it now and send it to the player. For security, the full link is only shown this
              once. Expires {{ shortDate(created.expiresAt) }}.
            </div>
            <div v-if="created.code" class="link-row">
              <code ref="linkBox">{{ link }}</code>
              <button type="button" class="btn btn-primary" @click="copyLink">
                {{ copied ? 'Copied ✓' : 'Copy link' }}
              </button>
            </div>
          </div>
        </section>

        <!-- Totals, as in the mockup. Expired also counts revoked and declined invites, like the filter. -->
        <dl class="totals">
          <div v-for="f in TOTALS" :key="f" class="total">
            <dt>{{ f }}</dt>
            <dd>{{ countFor(f) }}</dd>
          </div>
        </dl>

        <section class="card list-card" aria-labelledby="list-title">
          <div class="list-head">
            <h2 id="list-title">Invites</h2>
            <div class="segmented" role="group" aria-label="Show">
              <button
                v-for="f in FILTERS"
                :key="f"
                type="button"
                :aria-pressed="filter === f"
                @click="filter = f"
              >
                {{ f }}
              </button>
            </div>
          </div>

          <PageSkeleton v-if="loading" layout="rows" :count="4" />
          <p v-else-if="shown.length === 0" class="empty muted">No invites here.</p>

          <ul v-else-if="isPhone" class="invite-list">
            <li v-for="i in shown" :key="i.id">
              <div class="who">
                <span class="invite-title">{{ title(i) }}</span>
                <span class="pill" :class="PILL[i.status]">{{ LABEL[i.status] }}</span>
              </div>
              <div class="detail">
                <template v-if="i.status === 'Accepted'">
                  Joined {{ shortDate(i.usedAt) }} as
                  <RouterLink v-if="playerLink(i)" :to="playerLink(i)!" class="player">{{
                    i.usedBy
                  }}</RouterLink>
                  <strong v-else>{{ i.usedBy ?? 'a player' }}</strong>
                </template>
                <template v-else>{{ detail(i) }}</template>
              </div>
              <div class="created-line">
                Created {{ shortDate(i.createdAt) }} by {{ i.createdBy }}
              </div>
              <div v-if="i.canRegenerate || i.canRevoke" class="actions">
                <button
                  v-if="i.canRegenerate"
                  type="button"
                  class="btn btn-small"
                  @click="openDialog('regenerate', i)"
                >
                  <svg
                    aria-hidden="true"
                    width="14"
                    height="14"
                    viewBox="0 0 16 16"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="1.8"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  >
                    <path d="M13.5 8a5.5 5.5 0 1 1-1.6-3.9" />
                    <path d="M13.5 2.5v3h-3" />
                  </svg>
                  New link
                </button>
                <button
                  v-if="i.canRevoke"
                  type="button"
                  class="btn btn-small"
                  @click="openDialog('revoke', i)"
                >
                  Revoke
                </button>
              </div>
            </li>
          </ul>

          <table v-else class="invite-table">
            <thead>
              <tr>
                <th scope="col">Invite</th>
                <th scope="col">Status</th>
                <th scope="col">Created</th>
                <th scope="col"><span class="visually-hidden">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="i in shown" :key="i.id">
                <td class="invite-title">{{ title(i) }}</td>
                <td>
                  <span class="pill" :class="PILL[i.status]">{{ LABEL[i.status] }}</span>
                  <span class="detail">
                    <template v-if="i.status === 'Accepted'">
                      Joined {{ shortDate(i.usedAt) }} as
                      <RouterLink v-if="playerLink(i)" :to="playerLink(i)!" class="player">{{
                        i.usedBy
                      }}</RouterLink>
                      <strong v-else>{{ i.usedBy ?? 'a player' }}</strong>
                    </template>
                    <template v-else>{{ detail(i) }}</template>
                  </span>
                </td>
                <td class="muted">{{ shortDate(i.createdAt) }} · {{ i.createdBy }}</td>
                <td class="actions-cell">
                  <span class="actions">
                    <button
                      v-if="i.canRegenerate"
                      type="button"
                      class="btn btn-small"
                      @click="openDialog('regenerate', i)"
                    >
                      <svg
                        aria-hidden="true"
                        width="14"
                        height="14"
                        viewBox="0 0 16 16"
                        fill="none"
                        stroke="currentColor"
                        stroke-width="1.8"
                        stroke-linecap="round"
                        stroke-linejoin="round"
                      >
                        <path d="M13.5 8a5.5 5.5 0 1 1-1.6-3.9" />
                        <path d="M13.5 2.5v3h-3" />
                      </svg>
                      New link
                    </button>
                    <button
                      v-if="i.canRevoke"
                      type="button"
                      class="btn btn-small"
                      @click="openDialog('revoke', i)"
                    >
                      Revoke
                    </button>
                  </span>
                </td>
              </tr>
            </tbody>
          </table>
        </section>
      </template>
    </template>

    <div v-if="dialog" class="dialog-backdrop" @click.self="closeDialog" @keydown.esc="closeDialog">
      <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="invite-dialog-title">
        <h2 id="invite-dialog-title">
          {{ dialog.kind === 'revoke' ? 'Revoke this invite?' : 'Make a new link?' }}
        </h2>
        <p class="muted dialog-text">
          <template v-if="dialog.kind === 'revoke' && dialog.invite.invitedPlayerName">
            The invite to {{ dialog.invite.invitedPlayerName }} is cancelled straight away and
            leaves their notifications. You can send them a new one later.
          </template>
          <template v-else-if="dialog.kind === 'revoke'">
            The link for “{{ dialogName }}” stops working straight away. You can make a new link
            later if you need one.
          </template>
          <template v-else>
            This cancels the old link for “{{ dialogName }}” and makes a fresh one that expires in 7
            days. Send the player the new link.
          </template>
        </p>
        <p v-if="dialogError" class="form-error" role="alert">{{ dialogError }}</p>
        <div class="btn-row">
          <button type="button" class="btn" :disabled="dialogBusy" @click="closeDialog">
            Go back
          </button>
          <button
            ref="confirmButton"
            type="button"
            class="btn btn-primary"
            :disabled="dialogBusy"
            @click="confirmDialog"
          >
            {{ dialog.kind === 'revoke' ? 'Yes, revoke' : 'Yes, make a new link' }}
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.invites-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

.league-line {
  margin: 0.25rem 0 0;
}

.top {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1rem 1.5rem;
}

@media (max-width: 720px) {
  .top {
    flex-direction: column;
    align-items: stretch;
    gap: 0.875rem;
  }
}

h2 {
  margin: 0;
  font-size: 1.25rem;
}

.error-banner {
  padding: 0.75rem 0.875rem;
  border-radius: 8px;
  background: var(--error-bg);
  border: 1px solid var(--error-border);
  color: var(--error-text);
}

/* ---- No access ---- */
.no-access {
  padding: 1.75rem 1.5rem;
  text-align: center;
  color: var(--text-muted);
}

.no-access h2 {
  margin: 0.5rem 0 0.25rem;
  font-size: 1.35rem;
  color: var(--text);
}

.no-access p {
  margin: 0 0 1rem;
}

/* ---- Create ---- */
.mode {
  margin: 0.6rem 0 0.25rem;
}

/* Phones: the two choices sit side by side at equal width instead of wrapping onto a second grey line. */
@media (max-width: 720px) {
  .segmented.mode {
    display: grid;
    grid-template-columns: 1fr 1fr;
    width: 100%;
    box-sizing: border-box;
  }

  .segmented.mode button {
    padding: 0.35rem 0.5rem;
    line-height: 1.25;
  }
}

/* Waiting / Joined / Expired totals above the list. */
.totals {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 0.5rem;
  margin: 0;
}

.total {
  padding: 0.6rem 0.75rem;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--surface);
}

.total dt {
  font-size: 0.7rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
}

.total dd {
  margin: 0;
  font-size: 1.4rem;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}

.form-field select {
  box-sizing: border-box;
  width: 100%;
  min-height: 2.75rem;
  padding: 0.5rem 0.7rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  font: inherit;
}

.create .intro {
  margin: 0.25rem 0 0.875rem;
  font-size: 0.9rem;
}

.create-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 0.875rem;
}

.note-field {
  flex: 1 1 17.5rem;
}

.optional {
  font-weight: 400;
  color: var(--text-muted);
}

.expiry {
  display: flex;
  flex-direction: column;
  gap: 0.3rem;
}

.field-label {
  font-weight: 600;
  font-size: 0.85rem;
}

.segmented {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 3px;
  padding: 3px;
  border-radius: 8px;
  background: var(--surface-sunken);
}

.segmented button {
  min-height: 2.25rem;
  padding: 0 0.75rem;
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
  box-shadow: var(--shadow-raised);
}

.create .form-error {
  margin-top: 0.6rem;
}

.link-panel {
  margin-top: 1rem;
  padding: 0.875rem;
  border-radius: 10px;
  background: var(--info-bg);
  border: 1px solid var(--info-border);
  color: var(--info-text);
}

.link-title {
  font-weight: 700;
  margin-bottom: 0.125rem;
}

.link-note {
  font-size: 0.82rem;
  margin-bottom: 0.6rem;
}

.link-row {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}

.link-row code {
  flex: 1;
  min-width: 0;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border);
  font-size: 0.82rem;
  overflow-wrap: anywhere;
}

/* ---- List ---- */
.list-card {
  padding: 0;
  overflow: hidden;
}

.list-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.6rem;
  padding: 0.875rem 1.25rem;
}

.empty {
  margin: 0;
  padding: 1.1rem 1.25rem 1.4rem;
  border-top: 1px solid var(--border);
}

.invite-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.9rem;
}

.invite-table th {
  text-align: left;
  font-size: 0.75rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
  padding: 0.6rem 0.75rem;
  border-top: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
}

.invite-table td {
  padding: 0.75rem;
  border-bottom: 1px solid var(--border);
  vertical-align: middle;
}

.invite-table tr:last-child td {
  border-bottom: none;
}

.invite-table th:first-child,
.invite-table td:first-child {
  padding-left: 1.25rem;
}

.invite-title {
  font-weight: 600;
}

.invite-table .detail {
  display: block;
  margin-top: 0.25rem;
  font-size: 0.82rem;
  color: var(--text-muted);
}

.player {
  font-weight: 600;
}

.actions-cell {
  padding-right: 1.25rem;
  text-align: right;
  white-space: nowrap;
}

.actions {
  display: inline-flex;
  gap: 0.5rem;
}

.btn-small {
  min-height: 2.25rem;
  padding: 0.35rem 0.75rem;
  font-size: 0.875rem;
}

.invite-list {
  list-style: none;
  margin: 0;
  padding: 0;
}

.invite-list li {
  padding: 0.75rem 1rem;
  border-top: 1px solid var(--border);
}

.who {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 0.5rem;
}

.invite-list .detail {
  font-size: 0.82rem;
  color: var(--text-muted);
  margin-top: 0.125rem;
}

.created-line {
  font-size: 0.75rem;
  color: var(--text-muted);
}

.invite-list .actions {
  display: flex;
  margin-top: 0.5rem;
}

.dialog-text {
  margin: 0.5rem 0 0;
  font-size: 0.9rem;
}

.dialog .form-error {
  margin-top: 0.75rem;
}

@media (max-width: 640px) {
  h1 {
    font-size: var(--page-title-size-phone);
  }

  .create-row,
  .link-row {
    flex-direction: column;
    align-items: stretch;
  }

  .note-field {
    flex: none;
  }

  .list-head {
    padding: 0.875rem 1rem;
  }

  .empty {
    padding: 1rem;
  }
}
</style>
