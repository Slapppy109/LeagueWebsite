<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import * as api from '@/api/client'
import { dateRange, dayOnly, initials, relativeDay, shortDate } from '@/utils/format'
import PageSkeleton from '@/components/PageSkeleton.vue'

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
  const start = `${l.status === 'Draft' ? 'Starts' : 'Started'} ${dayOnly(l.startDate)}`
  // Leagues made with the Create league form know their end (the last round's last day).
  return l.endDate ? `${start} · ends ${dayOnly(l.endDate)}` : start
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
function openCreate() {
  form.value = blankForm()
  formErrors.value = {}
  triedCreate.value = false
  openPhase.value = null
  void open({ kind: 'create' })
}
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
  ['roundLengthDays', 'swissFromPoints', 'timeZone', 'gameSystem', 'startingElo', 'managerPlayerId', ''].flatMap(
    (k) => formErrors.value[k] ?? [],
  ),
)

const managerChoices = computed(() =>
  players.value.map((p) => ({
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

    <PageSkeleton v-if="loading" layout="admin" />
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
                    :aria-label="
                      (openPhase === i ? 'Done editing phase ' : 'Edit phase ') + (i + 1)
                    "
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
                      <select
                        :id="`phase-${i}-points`"
                        v-model.number="p.pointsLimit"
                        class="points"
                      >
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
                        ><abbr title="Elo K-factor: how far one game moves a rating"
                          >Elo K</abbr
                        ></label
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
  font-size: var(--page-title-size);
  line-height: 1.2;
}

h2 {
  margin: 0;
  font-size: 1.25rem;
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
  box-shadow: var(--shadow-raised);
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
  background: var(--highlight-bg);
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
  background: var(--avatar-bg);
  color: var(--avatar-text);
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

.admin-badge {
  background: var(--badge-bg);
  color: var(--badge-text);
  font-weight: 700;
}

.btn.small {
  min-height: 2.25rem;
  padding: 0.35rem 0.8rem;
  font-size: 0.875rem;
}

/* Delete actions: red, so they never look like the main button. */
.btn.danger {
  color: var(--danger-text);
  border-color: var(--danger);
}

.btn.danger:hover:not(:disabled) {
  background: var(--danger-hover-bg);
  border-color: var(--danger);
}

.btn.danger-solid {
  background: var(--danger);
  border-color: var(--danger);
  color: var(--danger-solid-text);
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
  max-width: 30rem;
  /* The Create league form can be taller than the window (an open phase, many phases): scroll inside it. */
  max-height: calc(100vh - 2rem);
  max-height: calc(100dvh - 2rem);
  overflow-y: auto;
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
