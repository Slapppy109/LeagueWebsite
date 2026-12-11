<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import * as api from '@/api/client'
import { dateRange, dayOnly, initials, relativeDay, shortDate } from '@/utils/format'

// Site admins only (the router sends everyone else home; the API checks again).
// Leagues: create and delete. Players: invite someone to the site (no league), and per player: site admin,
// Manager / Player in each league, a password reset link, delete the account.
const route = useRoute()
const router = useRouter()

type Tab = 'leagues' | 'players'
const tab = ref<Tab>(route.query.tab === 'players' ? 'players' : 'leagues')
function pickTab(t: Tab) {
  tab.value = t
  void router.replace({ query: t === 'players' ? { tab: 'players' } : {} })
}

const leagues = ref<api.AdminLeague[]>([])
const players = ref<api.AdminPlayer[]>([])
const loading = ref(true)
const loadError = ref('')
const banner = ref('')
const justCreated = ref<number | null>(null)

onMounted(async () => {
  try {
    ;[leagues.value, players.value] = await Promise.all([
      api.getAdminLeagues(),
      api.getAdminPlayers(),
    ])
  } catch (e) {
    loadError.value = message(e, 'Could not load the Admin page.')
  } finally {
    loading.value = false
  }
})

function message(e: unknown, fallback: string) {
  return e instanceof api.ApiError && e.message ? e.message : fallback
}

const STATUS: Record<api.LeagueStatus, string> = {
  Active: 'Active',
  Draft: 'Starting soon',
  Finished: 'Finished',
}
const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

// ---------------- Leagues ----------------
const leagueSummary = computed(() => {
  const count = (s: api.LeagueStatus) => leagues.value.filter((l) => l.status === s).length
  return `${count('Active')} running · ${count('Draft')} starting soon · ${count('Finished')} finished`
})
function leagueDates(l: api.AdminLeague) {
  if (l.status === 'Finished') return dateRange(l.startDate, l.endDate)
  if (!l.startDate) return 'No start date'
  return `${l.status === 'Draft' ? 'Starts' : 'Started'} ${dayOnly(l.startDate)}`
}
const managersText = (l: api.AdminLeague) =>
  l.managers.length ? l.managers.join(', ') : 'No manager'

// ---------------- Players ----------------
const query = ref('')
const shownPlayers = computed(() => {
  const q = query.value.trim().toLowerCase()
  return q
    ? players.value.filter((p) => `${p.displayName} ${p.email}`.toLowerCase().includes(q))
    : players.value
})
const playerSummary = computed(() => {
  const admins = players.value.filter((p) => p.isAdmin).length
  const managers = players.value.filter((p) => p.leagues.some((l) => l.role === 'Manager')).length
  return `${plural(players.value.length, 'account', 'accounts')} · ${plural(admins, 'admin', 'admins')} · ${plural(managers, 'league manager', 'league managers')}`
})
const leaguesText = (p: api.AdminPlayer) =>
  p.leagues.length
    ? p.leagues.map((l) => l.name + (l.role === 'Manager' ? ' (manager)' : '')).join(', ')
    : 'Site access only'
const lastSeen = (p: api.AdminPlayer) =>
  p.lastSignInAt ? (relativeDay(p.lastSignInAt).split(',')[0] ?? '') : 'Not yet'

function replacePlayer(updated: api.AdminPlayer) {
  players.value = players.value.map((p) => (p.id === updated.id ? updated : p))
}
async function refreshLeagues() {
  try {
    leagues.value = await api.getAdminLeagues()
  } catch {
    // the list just stays as it was
  }
}

// ---------------- Dialogs ----------------
type Dialog =
  | { kind: 'create' }
  | { kind: 'deleteLeague'; leagueId: number }
  | { kind: 'manage'; playerId: number }
  | { kind: 'reset'; playerId: number }
  | { kind: 'deletePlayer'; playerId: number }
  | { kind: 'invite' }
const dialog = ref<Dialog | null>(null)
const dialogEl = ref<HTMLElement | null>(null)
let returnFocus: HTMLElement | null = null
const busy = ref(false)
const dialogError = ref('')

async function open(d: Dialog, keepFocusTarget = false) {
  if (!keepFocusTarget) returnFocus = document.activeElement as HTMLElement | null
  dialog.value = d
  dialogError.value = ''
  await nextTick()
  dialogEl.value?.querySelector<HTMLElement>('[data-autofocus]')?.focus()
}
function close() {
  if (busy.value) return
  dialog.value = null
  link.value = null
  returnFocus?.focus()
}

const player = computed(() => {
  const d = dialog.value
  return d && 'playerId' in d ? (players.value.find((p) => p.id === d.playerId) ?? null) : null
})
const league = computed(() => {
  const d = dialog.value
  return d && d.kind === 'deleteLeague'
    ? (leagues.value.find((l) => l.id === d.leagueId) ?? null)
    : null
})

// Create a league
const GAME_SYSTEMS = ['Warhammer 40,000', 'Kill Team', 'Age of Sigmar']
const blankForm = () => ({
  name: '',
  gameSystem: GAME_SYSTEMS[0]!,
  startDate: '',
  startingElo: 1500,
  managerId: '',
  phases: [500, 1000, 1500],
})
const form = ref(blankForm())
const formErrors = ref<Record<string, string[]>>({})
function openCreate() {
  form.value = blankForm()
  formErrors.value = {}
  void open({ kind: 'create' })
}
// A name error goes away as soon as they change the name.
function clearNameError() {
  formErrors.value = Object.fromEntries(
    Object.entries(formErrors.value).filter(([k]) => k !== 'name'),
  )
}
function addPhase() {
  const last = form.value.phases[form.value.phases.length - 1] ?? 0
  form.value.phases.push(last + 500)
}
const managerChoices = computed(() =>
  players.value.map((p) => ({
    value: String(p.id),
    label: p.isYou ? `${p.displayName} (you)` : p.displayName,
  })),
)
async function submitCreate() {
  formErrors.value = {}
  dialogError.value = ''
  if (!form.value.name.trim()) {
    formErrors.value = { name: ['Give the league a name.'] }
    return
  }
  busy.value = true
  try {
    const created = await api.createLeague({
      name: form.value.name.trim(),
      gameSystem: form.value.gameSystem,
      startDate: form.value.startDate || null,
      startingElo: Number(form.value.startingElo) || 1500,
      managerPlayerId: form.value.managerId ? Number(form.value.managerId) : null,
      phasePoints: form.value.phases.map((p) => Number(p)),
    })
    busy.value = false
    await refreshLeagues()
    if (created.managers.length) players.value = await api.getAdminPlayers()
    justCreated.value = created.id
    banner.value = `Created ${created.name}. Send invites for it from the Invites page.`
    close()
  } catch (e) {
    busy.value = false
    if (e instanceof api.ApiError && Object.keys(e.fieldErrors).length)
      formErrors.value = e.fieldErrors
    else dialogError.value = message(e, 'Could not create the league.')
  }
}

// Delete a league / an account: type the name to confirm
const confirmText = ref('')
const confirmName = computed(
  () =>
    (dialog.value?.kind === 'deleteLeague' ? league.value?.name : player.value?.displayName) ?? '',
)
const confirmed = computed(
  () =>
    !!confirmName.value &&
    confirmText.value.trim().toLowerCase() === confirmName.value.trim().toLowerCase(),
)
function openDeleteLeague(l: api.AdminLeague) {
  confirmText.value = ''
  void open({ kind: 'deleteLeague', leagueId: l.id })
}
function openDeletePlayer(p: api.AdminPlayer) {
  confirmText.value = ''
  void open({ kind: 'deletePlayer', playerId: p.id }, true)
}
const leagueLead = computed(() =>
  league.value?.status === 'Active'
    ? 'This league is still running.'
    : league.value?.status === 'Draft'
      ? "This league hasn't started yet."
      : 'This league is finished.',
)
async function confirmDelete() {
  if (!confirmed.value || busy.value) return
  busy.value = true
  dialogError.value = ''
  try {
    if (dialog.value?.kind === 'deleteLeague' && league.value) {
      const gone = league.value
      await api.deleteLeague(gone.id)
      leagues.value = leagues.value.filter((l) => l.id !== gone.id)
      players.value = await api.getAdminPlayers()
      banner.value = `Deleted ${gone.name}.`
    } else if (player.value) {
      const gone = player.value
      await api.deletePlayer(gone.id)
      players.value = players.value.filter((p) => p.id !== gone.id)
      await refreshLeagues()
      banner.value = `Deleted ${gone.displayName}'s account.`
    }
    busy.value = false
    close()
  } catch (e) {
    busy.value = false
    dialogError.value = message(e, 'Could not delete it.')
  }
}

// Manage a player: site admin, league roles
const manageStatus = ref('')
function openManage(p: api.AdminPlayer) {
  manageStatus.value = ''
  void open({ kind: 'manage', playerId: p.id })
}
function backToManage(playerId: number) {
  void open({ kind: 'manage', playerId }, true)
}
async function toggleAdmin() {
  const p = player.value
  if (!p || p.isYou || busy.value) return
  busy.value = true
  dialogError.value = ''
  try {
    const updated = await api.setSiteAdmin(p.id, !p.isAdmin)
    replacePlayer(updated)
    manageStatus.value = updated.isAdmin
      ? `${p.displayName} is now a site admin.`
      : `${p.displayName} is no longer a site admin.`
  } catch (e) {
    dialogError.value = message(e, 'Could not change their site role.')
  } finally {
    busy.value = false
  }
}
async function toggleRole(l: api.AdminPlayerLeague) {
  const p = player.value
  if (!p || busy.value) return
  busy.value = true
  dialogError.value = ''
  const role: api.MemberRole = l.role === 'Manager' ? 'Player' : 'Manager'
  try {
    replacePlayer(await api.setLeagueRole(p.id, l.leagueId, role))
    manageStatus.value =
      role === 'Manager'
        ? `${p.displayName} is now a manager of ${l.name}.`
        : `${p.displayName} is now a player (not a manager) in ${l.name}.`
    await refreshLeagues()
  } catch (e) {
    dialogError.value = message(e, 'Could not change their role.')
  } finally {
    busy.value = false
  }
}

// Password reset link / site invite link: shown once
const link = ref<{ url: string; until: string } | null>(null)
const copied = ref(false)
const linkInput = ref<HTMLInputElement | null>(null)
const signOut = ref(true)
function openReset(playerId: number) {
  signOut.value = true
  link.value = null
  void open({ kind: 'reset', playerId }, true)
}
async function createReset() {
  const p = player.value
  if (!p || busy.value) return
  busy.value = true
  dialogError.value = ''
  try {
    const made = await api.createPasswordReset(p.id, signOut.value)
    link.value = {
      url: `${window.location.origin}${made.url}`,
      until: `expires ${shortDate(made.expiresAt)}`,
    }
    copied.value = false
    await nextTick()
    linkInput.value?.select()
  } catch (e) {
    dialogError.value = message(e, 'Could not make a reset link.')
  } finally {
    busy.value = false
  }
}

const EXPIRY = [3, 7, 14, 30]
const inviteDays = ref(7)
const inviteNote = ref('')
function openInvite() {
  inviteDays.value = 7
  inviteNote.value = ''
  link.value = null
  void open({ kind: 'invite' })
}
async function createSiteInvite() {
  if (busy.value) return
  busy.value = true
  dialogError.value = ''
  try {
    const made = await api.createInvite(null, inviteDays.value, inviteNote.value)
    link.value = {
      url: `${window.location.origin}/register?code=${encodeURIComponent(made.code ?? '')}`,
      until: `expires ${shortDate(made.expiresAt)}`,
    }
    copied.value = false
    await nextTick()
    linkInput.value?.select()
  } catch (e) {
    dialogError.value = message(e, 'Could not make the invite link.')
  } finally {
    busy.value = false
  }
}

async function copyLink() {
  if (!link.value) return
  try {
    await navigator.clipboard.writeText(link.value.url)
  } catch {
    // The clipboard API needs https (or localhost): on a plain-http home server, copy the selected text instead.
    linkInput.value?.select()
    document.execCommand('copy')
  }
  copied.value = true
}
</script>

<template>
  <div class="admin-page">
    <div>
      <h1>Admin</h1>
      <p class="muted lead">Only site admins see this page. Deleting can't be undone.</p>
    </div>

    <p v-if="loading" class="muted">Loading…</p>
    <div v-else-if="loadError" class="error-banner" role="alert">{{ loadError }}</div>

    <template v-else>
      <div class="segmented tabs" role="group" aria-label="Admin section">
        <button type="button" :aria-pressed="tab === 'leagues'" @click="pickTab('leagues')">
          Leagues ({{ leagues.length }})
        </button>
        <button type="button" :aria-pressed="tab === 'players'" @click="pickTab('players')">
          Players ({{ players.length }})
        </button>
      </div>

      <div v-if="banner" class="status-box banner" role="status">
        <span>{{ banner }}</span>
        <button type="button" class="link-button" @click="banner = ''">Dismiss</button>
      </div>

      <!-- Leagues -->
      <section v-if="tab === 'leagues'" class="card section" aria-labelledby="leagues-title">
        <div class="section-head">
          <div>
            <h2 id="leagues-title">Leagues</h2>
            <p class="muted small">{{ leagueSummary }}</p>
          </div>
          <button type="button" class="btn btn-primary" @click="openCreate">Create league</button>
        </div>

        <table class="data-table wide-only">
          <thead>
            <tr>
              <th>League</th>
              <th>Status</th>
              <th class="num">Players</th>
              <th>Manager</th>
              <th>Dates</th>
              <th><span class="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="l in leagues" :key="l.id" :class="{ fresh: l.id === justCreated }">
              <td>
                <RouterLink :to="{ name: 'players', params: { leagueId: l.id } }" class="strong">{{
                  l.name
                }}</RouterLink>
              </td>
              <td>
                <span class="pill" :class="l.status === 'Finished' ? 'pill-draw' : 'pill-win'">{{
                  STATUS[l.status]
                }}</span>
              </td>
              <td class="num">{{ l.playerCount }}</td>
              <td>{{ managersText(l) }}</td>
              <td class="muted">{{ leagueDates(l) }}</td>
              <td class="actions">
                <button
                  type="button"
                  class="btn small danger"
                  :aria-label="`Delete ${l.name}`"
                  @click="openDeleteLeague(l)"
                >
                  Delete
                </button>
              </td>
            </tr>
          </tbody>
        </table>

        <ul class="rows narrow-only">
          <li v-for="l in leagues" :key="l.id" :class="{ fresh: l.id === justCreated }">
            <div class="row-top">
              <RouterLink :to="{ name: 'players', params: { leagueId: l.id } }" class="strong">{{
                l.name
              }}</RouterLink>
              <span class="pill" :class="l.status === 'Finished' ? 'pill-draw' : 'pill-win'">{{
                STATUS[l.status]
              }}</span>
            </div>
            <p class="muted small">
              {{ l.playerCount }} players · Manager: {{ managersText(l) }} · {{ leagueDates(l) }}
            </p>
            <div>
              <button
                type="button"
                class="btn small danger"
                :aria-label="`Delete ${l.name}`"
                @click="openDeleteLeague(l)"
              >
                Delete
              </button>
            </div>
          </li>
        </ul>
        <p v-if="!leagues.length" class="muted empty">No leagues yet.</p>
      </section>

      <!-- Players -->
      <section v-else class="card section" aria-labelledby="players-title">
        <div class="section-head">
          <div>
            <h2 id="players-title">Players</h2>
            <p class="muted small">{{ playerSummary }}</p>
          </div>
          <div class="tools">
            <div class="form-field search">
              <label for="admin-search" class="visually-hidden">Search players</label>
              <input
                id="admin-search"
                v-model="query"
                type="search"
                placeholder="Search by name or email"
              />
            </div>
            <button type="button" class="btn btn-primary" @click="openInvite">
              Invite to site
            </button>
          </div>
        </div>

        <table class="data-table wide-only">
          <thead>
            <tr>
              <th>Player</th>
              <th>Email</th>
              <th>Leagues</th>
              <th>Joined</th>
              <th>Last signed in</th>
              <th><span class="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="p in shownPlayers" :key="p.id">
              <td>
                <span class="who">
                  <span class="avatar" aria-hidden="true">{{ initials(p.displayName) }}</span>
                  <span class="strong nowrap">{{ p.displayName }}</span>
                  <span v-if="p.isAdmin" class="pill admin-badge">Admin</span>
                  <span v-if="p.isYou" class="muted small nowrap">You</span>
                </span>
              </td>
              <td class="muted">{{ p.email }}</td>
              <td>{{ leaguesText(p) }}</td>
              <td class="muted nowrap">{{ dayOnly(p.joinedAt.slice(0, 10)) }}</td>
              <td class="muted nowrap">{{ lastSeen(p) }}</td>
              <td class="actions">
                <button
                  type="button"
                  class="btn small"
                  :aria-label="`Manage ${p.displayName}`"
                  @click="openManage(p)"
                >
                  Manage
                </button>
              </td>
            </tr>
            <tr v-if="!shownPlayers.length">
              <td colspan="6" class="muted">No one matches that search.</td>
            </tr>
          </tbody>
        </table>

        <ul class="rows narrow-only">
          <li v-for="p in shownPlayers" :key="p.id" class="player-row">
            <span class="avatar" aria-hidden="true">{{ initials(p.displayName) }}</span>
            <div class="player-text">
              <div class="row-top start">
                <span class="strong">{{ p.displayName }}</span>
                <span v-if="p.isAdmin" class="pill admin-badge">Admin</span>
                <span v-if="p.isYou" class="muted small">You</span>
              </div>
              <p class="muted small break">{{ p.email }}</p>
              <p class="small">{{ leaguesText(p) }}</p>
              <p class="muted small">
                Joined {{ dayOnly(p.joinedAt.slice(0, 10)) }} · last signed in
                {{ lastSeen(p).toLowerCase() }}
              </p>
              <div>
                <button
                  type="button"
                  class="btn small"
                  :aria-label="`Manage ${p.displayName}`"
                  @click="openManage(p)"
                >
                  Manage
                </button>
              </div>
            </div>
          </li>
          <li v-if="!shownPlayers.length" class="muted">No one matches that search.</li>
        </ul>
      </section>
    </template>

    <!-- Dialogs -->
    <div v-if="dialog" class="dialog-backdrop" @click.self="close" @keydown.esc="close">
      <!-- Create a league -->
      <div
        v-if="dialog.kind === 'create'"
        ref="dialogEl"
        class="dialog wide-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="create-title"
      >
        <h2 id="create-title">Create a league</h2>
        <p class="muted dialog-text">It starts as Starting soon. Players join through invites.</p>
        <form class="stack" novalidate @submit.prevent="submitCreate">
          <div class="form-field">
            <label for="league-name">League name</label>
            <input
              id="league-name"
              v-model="form.name"
              @input="clearNameError"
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
          <div class="field-row">
            <div class="form-field grow">
              <label for="league-system">Game system</label>
              <select id="league-system" v-model="form.gameSystem">
                <option v-for="g in GAME_SYSTEMS" :key="g">{{ g }}</option>
              </select>
            </div>
            <div class="form-field">
              <label for="league-start">Start date</label>
              <input id="league-start" v-model="form.startDate" type="date" />
            </div>
            <div class="form-field elo">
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
            <select
              id="league-manager"
              v-model="form.managerId"
              aria-describedby="league-manager-hint"
            >
              <option value="">No one yet</option>
              <option v-for="m in managerChoices" :key="m.value" :value="m.value">
                {{ m.label }}
              </option>
            </select>
            <p id="league-manager-hint" class="hint">
              They join the league as a player and can send invites for it. You manage every league
              anyway.
            </p>
          </div>
          <fieldset class="phases">
            <legend>Phases</legend>
            <div v-for="(_, i) in form.phases" :key="i" class="phase">
              <label :for="`phase-${i}`">Phase {{ i + 1 }}</label>
              <input
                :id="`phase-${i}`"
                v-model.number="form.phases[i]"
                type="number"
                min="1"
                max="10000"
              />
              <span class="muted">pts</span>
            </div>
            <div class="phase-tools">
              <button
                v-if="form.phases.length < 12"
                type="button"
                class="link-button"
                @click="addPhase"
              >
                Add phase
              </button>
              <button
                v-if="form.phases.length > 1"
                type="button"
                class="link-button"
                @click="form.phases.pop()"
              >
                Remove last phase
              </button>
            </div>
            <p v-if="formErrors.phasePoints" class="form-error">{{ formErrors.phasePoints[0] }}</p>
            <p class="hint">
              Each phase starts with Win 3 · Draw 2 · Loss 1 league points, up to 3 paint points and
              an Elo K-factor of 10.
            </p>
          </fieldset>
          <p v-if="formErrors.managerPlayerId" class="form-error">
            {{ formErrors.managerPlayerId[0] }}
          </p>
          <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
          <div class="btn-row">
            <button type="button" class="btn" :disabled="busy" @click="close">Cancel</button>
            <button type="submit" class="btn btn-primary" :disabled="busy">
              {{ busy ? 'Creating…' : 'Create league' }}
            </button>
          </div>
        </form>
      </div>

      <!-- Delete a league / an account -->
      <div
        v-else-if="
          (dialog.kind === 'deleteLeague' && league) || (dialog.kind === 'deletePlayer' && player)
        "
        ref="dialogEl"
        class="dialog"
        role="alertdialog"
        aria-modal="true"
        aria-labelledby="delete-title"
      >
        <h2 id="delete-title">
          {{
            dialog.kind === 'deleteLeague'
              ? `Delete ${league!.name}?`
              : `Delete ${player!.displayName}'s account?`
          }}
        </h2>
        <div class="warn-box">
          <template v-if="dialog.kind === 'deleteLeague'">
            <p class="strong">{{ leagueLead }}</p>
            <ul>
              <li>Deletes its phases, matches, results, standings, rosters and paint photos.</li>
              <li>
                Removes its {{ plural(league!.playerCount, 'player', 'players') }} from it and
                cancels its open invites.
              </li>
              <li>Players keep their accounts and their other leagues.</li>
            </ul>
          </template>
          <template v-else>
            <p class="strong">They can no longer sign in.</p>
            <ul>
              <li v-if="player!.leagues.length">
                In {{ player!.leagues.map((l) => l.name).join(' and ') }} they're shown as “Deleted
                player”, and their unplayed games are cancelled.
              </li>
              <li v-else>They aren't in any league.</li>
              <li>Deletes their rosters, paint photos, invites and notifications.</li>
              <li>
                Games they played stay in other players' history, so standings and Elo don't change.
              </li>
            </ul>
          </template>
        </div>
        <div class="form-field">
          <label for="confirm-name">{{
            dialog.kind === 'deleteLeague'
              ? 'Type the league name to confirm'
              : 'Type their name to confirm'
          }}</label>
          <input
            id="confirm-name"
            v-model="confirmText"
            data-autofocus
            type="text"
            autocomplete="off"
            :placeholder="confirmName"
          />
          <p class="hint">This can't be undone.</p>
        </div>
        <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
        <div class="btn-row">
          <button type="button" class="btn" :disabled="busy" @click="close">Cancel</button>
          <button
            type="button"
            class="btn danger-solid"
            :aria-disabled="!confirmed || busy"
            :class="{ off: !confirmed || busy }"
            @click="confirmDelete"
          >
            {{
              busy
                ? 'Deleting…'
                : dialog.kind === 'deleteLeague'
                  ? 'Delete league'
                  : 'Delete account'
            }}
          </button>
        </div>
      </div>

      <!-- Manage a player -->
      <div
        v-else-if="dialog.kind === 'manage' && player"
        ref="dialogEl"
        class="dialog manage"
        role="dialog"
        aria-modal="true"
        aria-labelledby="manage-title"
      >
        <div class="who big">
          <span class="avatar" aria-hidden="true">{{ initials(player.displayName) }}</span>
          <div>
            <h2 id="manage-title">{{ player.displayName }}</h2>
            <p class="muted small break">{{ player.email }}</p>
          </div>
        </div>
        <p v-if="manageStatus" class="status-box" role="status">{{ manageStatus }}</p>
        <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
        <section class="part">
          <h3>Site role</h3>
          <div class="part-row">
            <div>
              <span class="strong">{{ player.isAdmin ? 'Site admin' : 'Player' }}</span>
              <p class="muted small">
                {{
                  player.isAdmin
                    ? 'Manages every league and sees this page.'
                    : 'Only their own pages, plus any league they manage.'
                }}
              </p>
            </div>
            <button
              v-if="!player.isYou"
              type="button"
              class="btn small"
              data-autofocus
              :disabled="busy"
              @click="toggleAdmin"
            >
              {{ player.isAdmin ? 'Remove admin' : 'Make admin' }}
            </button>
          </div>
        </section>
        <section class="part">
          <h3>League roles</h3>
          <p class="muted small">Managers send invites and handle results for their league.</p>
          <p v-if="!player.leagues.length" class="muted small">
            Not in any league yet: site access only.
          </p>
          <ul class="roles">
            <li v-for="l in player.leagues" :key="l.leagueId">
              <span class="role-name">
                {{ l.name }}
                <span class="pill" :class="l.role === 'Manager' ? 'pill-warn' : 'pill-draw'">{{
                  l.role
                }}</span>
              </span>
              <button
                type="button"
                class="btn small"
                :disabled="busy"
                :aria-label="
                  l.role === 'Manager'
                    ? `Make ${player.displayName} a player in ${l.name}`
                    : `Make ${player.displayName} a manager of ${l.name}`
                "
                @click="toggleRole(l)"
              >
                {{ l.role === 'Manager' ? 'Make player' : 'Make manager' }}
              </button>
            </li>
          </ul>
        </section>
        <section class="part">
          <h3>Password</h3>
          <div class="part-row">
            <p class="muted small">Make a one-time link they use to choose a new password.</p>
            <button type="button" class="btn small" :disabled="busy" @click="openReset(player.id)">
              Reset password
            </button>
          </div>
        </section>
        <div class="manage-foot">
          <button
            v-if="!player.isYou"
            type="button"
            class="btn small danger"
            :disabled="busy"
            @click="openDeletePlayer(player)"
          >
            Delete account
          </button>
          <p v-else class="muted small">
            This is you: you can't delete your own account or remove your admin role.
          </p>
          <button type="button" class="btn btn-primary" :disabled="busy" @click="close">
            Done
          </button>
        </div>
      </div>

      <!-- Reset password -->
      <div
        v-else-if="dialog.kind === 'reset' && player"
        ref="dialogEl"
        class="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="reset-title"
      >
        <h2 id="reset-title">
          {{
            link
              ? `Reset link for ${player.displayName}`
              : `Reset ${player.displayName}'s password?`
          }}
        </h2>
        <template v-if="!link">
          <p class="dialog-text">
            Make a one-time link they use to choose a new password. Send it to them yourself, by
            text, email or Discord. It works once and expires in 24 hours.
          </p>
          <label class="check">
            <input v-model="signOut" type="checkbox" data-autofocus />
            <span
              >Sign them out everywhere now. Their old password stops working until they set a new
              one.</span
            >
          </label>
          <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
          <div class="btn-row">
            <button type="button" class="btn" :disabled="busy" @click="backToManage(player.id)">
              Back
            </button>
            <button type="button" class="btn btn-primary" :disabled="busy" @click="createReset">
              {{ busy ? 'Making…' : 'Create reset link' }}
            </button>
          </div>
        </template>
        <template v-else>
          <p class="dialog-text">
            {{
              signOut
                ? `${player.displayName} is signed out everywhere. Send them this link to choose a new password.`
                : `Send ${player.displayName} this link to choose a new password. Their current password works until they do.`
            }}
          </p>
          <div class="link-row">
            <label for="reset-link" class="visually-hidden">Reset link</label>
            <input id="reset-link" ref="linkInput" :value="link.url" readonly />
            <button type="button" class="btn" @click="copyLink">
              {{ copied ? 'Copied' : 'Copy' }}
            </button>
          </div>
          <p class="hint">This link is shown once. Works once, {{ link.until }}.</p>
          <div class="btn-row">
            <button type="button" class="btn btn-primary" data-autofocus @click="close">
              Done
            </button>
          </div>
        </template>
      </div>

      <!-- Invite to site (no league) -->
      <div
        v-else-if="dialog.kind === 'invite'"
        ref="dialogEl"
        class="dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="invite-title"
      >
        <h2 id="invite-title">{{ link ? 'Invite link ready' : 'Invite someone to the site' }}</h2>
        <template v-if="!link">
          <p class="muted dialog-text">
            The link makes an account with no league. Add them to a league later from the Invites
            page.
          </p>
          <div class="form-field">
            <label for="invite-note"
              >Who is it for? <span class="muted normal">(optional)</span></label
            >
            <input
              id="invite-note"
              v-model="inviteNote"
              data-autofocus
              type="text"
              maxlength="100"
              placeholder="e.g. Lee from the game store"
            />
          </div>
          <p class="strong small expires-label">Link expires in</p>
          <div class="segmented" role="group" aria-label="Link expires in">
            <button
              v-for="d in EXPIRY"
              :key="d"
              type="button"
              :aria-pressed="inviteDays === d"
              @click="inviteDays = d"
            >
              {{ d }} days
            </button>
          </div>
          <div v-if="dialogError" class="error-box" role="alert">{{ dialogError }}</div>
          <div class="btn-row">
            <button type="button" class="btn" :disabled="busy" @click="close">Cancel</button>
            <button
              type="button"
              class="btn btn-primary"
              :disabled="busy"
              @click="createSiteInvite"
            >
              {{ busy ? 'Making…' : 'Create link' }}
            </button>
          </div>
        </template>
        <template v-else>
          <p class="dialog-text">Send this to the person you're inviting. It works once.</p>
          <div class="link-row">
            <label for="invite-link" class="visually-hidden">Invite link</label>
            <input id="invite-link" ref="linkInput" :value="link.url" readonly />
            <button type="button" class="btn" @click="copyLink">
              {{ copied ? 'Copied' : 'Copy' }}
            </button>
          </div>
          <p class="hint">
            This link is shown once, {{ link.until }}. It's also listed on the Invites page under No
            league.
          </p>
          <div class="btn-row">
            <button type="button" class="btn btn-primary" data-autofocus @click="close">
              Done
            </button>
          </div>
        </template>
      </div>
    </div>
  </div>
</template>

<style scoped>
.admin-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

h1 {
  margin: 0;
  font-size: 1.9rem;
  line-height: 1.2;
}

h2 {
  margin: 0;
  font-size: 1.2rem;
}

h3 {
  margin: 0 0 0.25rem;
  font-size: 1rem;
}

.lead {
  margin: 0.25rem 0 0;
}

p {
  margin: 0;
}

.small {
  font-size: 0.85rem;
}

.strong {
  font-weight: 600;
}

.normal {
  font-weight: 400;
}

.nowrap {
  white-space: nowrap;
}

.break {
  overflow-wrap: anywhere;
}

/* Tabs and choices: the site's segmented control. */
.segmented {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 3px;
  padding: 3px;
  border-radius: 8px;
  background: var(--surface-sunken);
  align-self: flex-start;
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
  box-shadow: 0 1px 2px rgba(21, 13, 11, 0.15);
}

.banner {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 1rem;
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

.section {
  padding: 0;
  overflow: hidden;
}

.section-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 1rem;
  flex-wrap: wrap;
  padding: 1rem 1.25rem;
}

.empty {
  padding: 0 1.25rem 1rem;
}

.tools {
  display: flex;
  align-items: center;
  gap: 0.6rem;
}

.search {
  width: 17rem;
}

.data-table th,
.data-table td {
  padding-left: 0.75rem;
  padding-right: 0.75rem;
}

.data-table th {
  padding-top: 0.6rem;
  padding-bottom: 0.6rem;
  background: var(--bg);
  border-top: 1px solid var(--border);
}

.data-table th:first-child,
.data-table td:first-child {
  padding-left: 1.25rem;
}

.data-table th:last-child,
.data-table td:last-child {
  padding-right: 1.25rem;
}

.data-table td a.strong {
  color: var(--text);
}

.actions {
  text-align: right;
  white-space: nowrap;
}

.fresh {
  background: var(--martian-50);
}

:root[data-theme='dark'] .fresh {
  background: var(--night-700);
}

.who {
  display: flex;
  align-items: center;
  gap: 0.6rem;
}

.who.big {
  gap: 0.8rem;
  margin-bottom: 0.9rem;
}

.avatar {
  width: 2rem;
  height: 2rem;
  border-radius: 50%;
  background: var(--rust-100);
  color: var(--rust-700);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 0.75rem;
  font-weight: 700;
  flex-shrink: 0;
}

.who.big .avatar {
  width: 2.75rem;
  height: 2.75rem;
  font-size: 0.95rem;
}

:root[data-theme='dark'] .avatar {
  background: var(--rust-800);
  color: var(--rust-100);
}

.admin-badge {
  background: #e5770d;
  color: #150d0b;
  font-weight: 700;
}

.btn.small {
  min-height: 2.25rem;
  padding: 0.35rem 0.8rem;
  font-size: 0.875rem;
}

/* Delete actions: red, so they never look like the main button. */
.btn.danger {
  color: #b42318;
  border-color: #b42318;
}

.btn.danger:hover:not(:disabled) {
  background: #fdecea;
  border-color: #b42318;
}

:root[data-theme='dark'] .btn.danger {
  color: #f4a99f;
}

:root[data-theme='dark'] .btn.danger:hover:not(:disabled) {
  background: #41220f;
}

.btn.danger-solid {
  background: #b42318;
  border-color: #b42318;
  color: #ffffff;
}

.btn.danger-solid.off {
  opacity: 0.5;
  cursor: not-allowed;
}

/* Phones: lists instead of tables. */
.rows {
  list-style: none;
  margin: 0;
  padding: 0;
  border-top: 1px solid var(--border);
}

.rows li {
  padding: 0.875rem 1rem;
  border-bottom: 1px solid var(--border);
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
}

.rows li:last-child {
  border-bottom: none;
}

.row-top {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.6rem;
}

.row-top.start {
  justify-content: flex-start;
  align-items: center;
  flex-wrap: wrap;
}

.rows .player-row {
  flex-direction: row;
  gap: 0.75rem;
}

.player-text {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
}

.narrow-only {
  display: none;
}

/* Dialogs */
.wide-dialog {
  max-width: 35rem;
}

.manage {
  max-width: 34rem;
}

.dialog-text {
  margin: 0.4rem 0 1rem;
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

.field-row .elo {
  width: 7.5rem;
}

.phases {
  border: 1px solid var(--border);
  border-radius: 10px;
  margin: 0;
  padding: 0.6rem 0.9rem 0.8rem;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.phases legend {
  font-weight: 600;
  font-size: 0.85rem;
  padding: 0 0.3rem;
}

.phase {
  display: flex;
  align-items: center;
  gap: 0.6rem;
}

.phase label {
  width: 4.5rem;
  font-size: 0.9rem;
}

.phase input {
  box-sizing: border-box;
  width: 7rem;
  min-height: 2.5rem;
  padding: 0.4rem 0.6rem;
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  background: var(--surface);
  color: var(--text);
  font: inherit;
}

.phase-tools {
  display: flex;
  gap: 1rem;
}

.warn-box {
  margin: 0.6rem 0 1rem;
  padding: 0.75rem 0.875rem;
  border-radius: 8px;
  background: var(--error-bg);
  border: 1px solid var(--error-border);
  color: var(--error-text);
  font-size: 0.9rem;
}

.warn-box ul {
  margin: 0.35rem 0 0;
  padding-left: 1.1rem;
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

.part {
  border-top: 1px solid var(--border);
  padding: 0.75rem 0;
}

.part-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  flex-wrap: wrap;
}

.roles {
  list-style: none;
  margin: 0.5rem 0 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.roles li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.6rem;
  flex-wrap: wrap;
}

.role-name {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.9rem;
}

.manage .status-box {
  margin-bottom: 0.75rem;
}

.manage-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  border-top: 1px solid var(--border);
  padding-top: 0.9rem;
}

.manage-foot .btn-primary {
  margin-left: auto;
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

.link-row {
  display: flex;
  gap: 0.5rem;
}

.link-row input {
  flex: 1;
  min-width: 0;
  min-height: 2.75rem;
  box-sizing: border-box;
  padding: 0.5rem 0.7rem;
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  background: var(--bg);
  color: var(--text);
  font: inherit;
  font-size: 0.85rem;
}

.link-row + .hint {
  margin-top: 0.4rem;
}

.expires-label {
  margin: 0.9rem 0 0.35rem;
}

@media (max-width: 560px) {
  /* Phones: each league role on its own line, its button underneath, so the rows line up. */
  .roles li {
    flex-direction: column;
    align-items: flex-start;
    gap: 0.35rem;
  }
}

@media (max-width: 720px) {
  .wide-only {
    display: none;
  }

  .narrow-only {
    display: block;
  }

  .tabs {
    display: flex;
    align-self: stretch;
  }

  .tabs button {
    flex: 1;
  }

  .tools {
    width: 100%;
    flex-wrap: wrap;
  }

  .search {
    width: auto;
    flex: 1 1 100%;
  }

  .tools .btn {
    flex: 1 1 100%;
  }

  .section-head {
    padding: 0.875rem 1rem;
  }
}
</style>
