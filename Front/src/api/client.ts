// Small wrapper around fetch for calling the .NET API.
// In development, Vite proxies /api to the API (see vite.config.ts), so paths start with /api.
// Sign-in uses an HttpOnly cookie that the browser sends automatically.

/** Error from the API. `fieldErrors` holds validation messages keyed by camelCase field name ("" = general). */
export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public fieldErrors: Record<string, string[]> = {},
    /** ProblemDetails "type", e.g. "already-member" from POST /invites/accept. */
    public type = '',
  ) {
    super(message)
  }
}

/** The API's own error text when it sent one, else `fallback` (network errors, empty messages). */
export function errorMessage(e: unknown, fallback: string): string {
  return e instanceof ApiError && e.message ? e.message : fallback
}

interface ProblemDetails {
  type?: string
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

function toCamelCase(key: string): string {
  const clean = key.replace(/^\$\./, '')
  return clean.charAt(0).toLowerCase() + clean.slice(1)
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const isForm = body instanceof FormData
  const response = await fetch(`/api${path}`, {
    method,
    headers: {
      Accept: 'application/json',
      // FormData sets its own multipart Content-Type (with the boundary).
      ...(body !== undefined && !isForm ? { 'Content-Type': 'application/json' } : {}),
    },
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    credentials: 'include',
  })

  if (!response.ok) {
    let message = `Request failed (${response.status})`
    const fieldErrors: Record<string, string[]> = {}
    let type = ''
    if (response.status === 429) {
      message = 'Too many attempts. Wait a minute and try again.'
    }
    try {
      const problem = (await response.json()) as ProblemDetails
      if (problem.errors) {
        for (const [key, messages] of Object.entries(problem.errors)) {
          fieldErrors[toCamelCase(key)] = messages
        }
      }
      message = problem.detail ?? problem.title ?? message
      // ASP.NET fills in an RFC link when no type is given; only short custom types mean something here.
      if (problem.type && !problem.type.startsWith('http')) type = problem.type
    } catch {
      // no JSON body
    }
    throw new ApiError(response.status, message, fieldErrors, type)
  }

  if (response.status === 413) {
    throw new ApiError(413, 'That file is too large.')
  }
  if (response.status === 204) {
    return undefined as T
  }
  return (await response.json()) as T
}

export const apiGet = <T>(path: string) => request<T>('GET', path)
export const apiPost = <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {})
export const apiPut = <T>(path: string, body?: unknown) => request<T>('PUT', path, body ?? {})
export const apiDelete = <T = void>(path: string) => request<T>('DELETE', path)
export const apiUpload = <T>(path: string, form: FormData) => request<T>('POST', path, form)

// ---------- Health ----------

export interface HealthResponse {
  status: string
  /** "ok", or the database error message */
  database: string
  serverTimeUtc: string
}

export const getHealth = () => apiGet<HealthResponse>('/health')

// ---------- Leagues ----------

export type LeagueStatus = 'Draft' | 'Active' | 'Finished'

export interface LeagueSummary {
  id: number
  name: string
  description: string | null
  gameSystem: string
  status: LeagueStatus
  startDate: string | null
  endDate: string | null
  playerCount: number
  currentPhase: string | null
  currentPointsLimit: number | null
}

export const getActiveLeagues = () => apiGet<LeagueSummary[]>('/leagues')

// ---------- Auth ----------

export type MemberRole = 'Player' | 'Manager'

export interface MyLeague {
  leagueId: number
  name: string
  role: MemberRole
}

export interface Me {
  playerId: number
  displayName: string
  email: string
  isAdmin: boolean
  leagues: MyLeague[]
}

export interface RegisterRequest {
  inviteCode: string
  email: string
  password: string
  displayName: string
}

export const getMe = () => apiGet<Me>('/auth/me')
export const login = (email: string, password: string, rememberMe: boolean) =>
  apiPost<Me>('/auth/login', { email, password, rememberMe })
export const register = (request: RegisterRequest) => apiPost<Me>('/auth/register', request)
export const logout = () => apiPost<void>('/auth/logout')

// ---------- Invites ----------

export interface InviteLeagueOption {
  id: number
  name: string
  status: LeagueStatus
}

export interface InviteOptions {
  canInviteWithoutLeague: boolean
  leagues: InviteLeagueOption[]
}

/** Returned once: only the code's hash is stored, so the link can't be shown again later. */
export interface CreatedInvite {
  id: number
  code: string | null
  leagueId: number | null
  note: string | null
  expiresAt: string
  /** Direct invite: sent to this player's bell, and code is null. */
  invitedPlayerId?: number | null
  invitedPlayerName?: string | null
}

/**
 * Pending = waiting for the player, Accepted = they joined, Revoked = cancelled or replaced by a new link,
 * Declined = a player who was invited directly said no.
 */
export type InviteStatus = 'Pending' | 'Accepted' | 'Expired' | 'Revoked' | 'Declined'

export interface InviteSummary {
  id: number
  leagueId: number | null
  leagueName: string | null
  note: string | null
  createdBy: string
  createdAt: string
  expiresAt: string
  usedAt: string | null
  usedBy: string | null
  usedByPlayerId: number | null
  revokedAt: string | null
  replacedByInviteId: number | null
  /** Direct invite: the existing player it was sent to. */
  invitedPlayerId: number | null
  invitedPlayerName: string | null
  declinedAt: string | null
  status: InviteStatus
  canRegenerate: boolean
  canRevoke: boolean
}

export const INVITE_NOTE_MAX = 100

export const getInviteOptions = () => apiGet<InviteOptions>('/invites/options')
/** leagueId 0 = invites that join no league (admins only). */
export const getInvites = (leagueId?: number) =>
  apiGet<InviteSummary[]>(leagueId === undefined ? '/invites' : `/invites?leagueId=${leagueId}`)
export const createInvite = (
  leagueId: number | null,
  expiresInDays: number,
  note: string,
  invitedPlayerId: number | null = null,
) =>
  apiPost<CreatedInvite>('/invites', {
    leagueId,
    expiresInDays,
    note: note.trim() || null,
    invitedPlayerId,
  })
export const revokeInvite = (id: number) => apiDelete(`/invites/${id}`)
/** "New link": cancels the old invite and returns a new code that lasts 7 days. */
export const regenerateInvite = (id: number) => apiPost<CreatedInvite>(`/invites/${id}/regenerate`)

/** A player with an account who could be invited straight to the league (no link). */
export interface InviteCandidate {
  playerId: number
  displayName: string
  /** "Winter Growth League" — the leagues you share. */
  sharedLeagues: string
}
export const getInviteCandidates = (leagueId: number) =>
  apiGet<InviteCandidate[]>(`/invites/candidates?leagueId=${leagueId}`)

// ---------- Receiving an invite ----------

export interface InviteLeagueInfo {
  id: number
  name: string
  gameSystem: string
  status: LeagueStatus
  playerCount: number
  startDate: string | null
  currentPhaseNumber: number | null
  phaseCount: number
  pointsLimit: number | null
  startingElo: number
  /** False: a league of rounds only. */
  usesPhases: boolean
}

export type InvitePreviewStatus = 'Valid' | 'Expired' | 'Revoked' | 'Used' | 'NotFound'

/** What the page an invite link opens shows. */
export interface InvitePreview {
  status: InvitePreviewStatus
  league: InviteLeagueInfo | null
  invitedBy: string | null
  /** "league manager" or "site admin" */
  invitedByRole: string | null
  expiresAt: string | null
  /** The invite joins no league: it can only create a new account. */
  createsAccountOnly: boolean
  signedInAs: { displayName: string; email: string; otherLeagues: string[] } | null
  alreadyMember: boolean
}

export interface JoinedLeague {
  leagueId: number
  leagueName: string
}

/** A direct invite waiting for you (My leagues banner). */
export interface InviteForMe {
  id: number
  league: InviteLeagueInfo
  invitedBy: string
  createdAt: string
  expiresAt: string
}

export const getInvitePreview = (code: string) =>
  apiGet<InvitePreview>(`/invites/preview?code=${encodeURIComponent(code)}`)
/** Signed in: join the league of a link invite. 409 with type "already-member" leaves the invite unused. */
export const acceptInviteCode = (code: string) => apiPost<JoinedLeague>('/invites/accept', { code })
export const getMyInvites = () => apiGet<InviteForMe[]>('/me/invites')
export const acceptInvite = (id: number) => apiPost<JoinedLeague>(`/invites/${id}/accept`)
export const declineInvite = (id: number) => apiPost<void>(`/invites/${id}/decline`)

// ---------- League detail & players ----------

export type PhaseStatus = 'Upcoming' | 'Active' | 'Finished'

export interface PhaseInfo {
  id: number
  phaseNumber: number
  name: string
  pointsLimit: number
  winPoints: number
  lossPoints: number
  drawPoints: number
  maxPaintPoints: number
  eloKFactor: number
  startDate: string | null
  endDate: string | null
  status: PhaseStatus
}

export interface LeagueDetail {
  id: number
  name: string
  description: string | null
  gameSystem: string
  status: LeagueStatus
  startDate: string | null
  endDate: string | null
  startingElo: number
  noShowWinnerScore: number
  currentPhaseId: number | null
  phases: PhaseInfo[]
  /** False: a league of rounds only, with no painting. It has one phase, which pages don't show. */
  usesPhases: boolean
  /** The active phase's round being played; null when no phase is active or it has no rounds. */
  currentRound: RoundInfo | null
}

/** A round of the active phase: the first whose deadline hasn't passed, else the last. */
export interface RoundInfo {
  roundNumber: number
  roundCount: number
  startsOn: string | null
  playBy: string | null
}

// ---------- Force Disposition ----------

/** Warhammer 40,000 (11th edition) Force Disposition: picked per battle; each roster has a usual one. */
export type ForceDisposition =
  'TakeAndHold' | 'Disruption' | 'PurgeTheFoe' | 'PriorityAssets' | 'Reconnaissance'

export const FORCE_DISPOSITIONS: { value: ForceDisposition; label: string }[] = [
  { value: 'TakeAndHold', label: 'Take and Hold' },
  { value: 'Disruption', label: 'Disruption' },
  { value: 'PurgeTheFoe', label: 'Purge the Foe' },
  { value: 'PriorityAssets', label: 'Priority Assets' },
  { value: 'Reconnaissance', label: 'Reconnaissance' },
]

export const dispositionLabel = (d: ForceDisposition | null | undefined) =>
  FORCE_DISPOSITIONS.find((x) => x.value === d)?.label ?? ''

export interface PlayerListItem {
  playerId: number
  displayName: string
  faction: string | null
  forceDisposition: ForceDisposition | null
  elo: number
  leaguePoints: number
  position: number
  role: MemberRole
  isMe: boolean
  /** Confirmed games in this league; wins include wins by default. */
  record: { games: number; wins: number; losses: number; draws: number; winsByDefault: number }
}

export interface RosterStatus {
  canEdit: boolean
  reason: string
}

export interface PlayerSummary {
  playerId: number
  displayName: string
  avatarUrl: string | null
  role: MemberRole
  isMe: boolean
  faction: string | null
  forceDisposition: ForceDisposition | null
  elo: number
  eloChangeThisPhase: number
  peakElo: number
  rank: number
  playerCount: number
  leaguePoints: {
    total: number
    fromMatches: number
    fromPainting: number
    fromAdjustments: number
  }
  record: { games: number; wins: number; losses: number; draws: number; winsByDefault: number }
  currentPhase: PhaseInfo | null
  gamesThisPhase: number
  atAGlance: {
    roster: RosterStatus
    listPoints: number | null
    pointsLimit: number | null
    paintStatus: string
    paintPointsEarned: number
    paintPointsMax: number
  }
  adjustments: {
    id: number
    points: number
    reason: string
    phaseId: number
    phaseName: string
    issuedByName: string
    issuedByRole: string
    createdAt: string
    matchId: number | null
  }[]
}

export interface EloPoint {
  index: number
  matchId: number | null
  phaseId: number | null
  date: string | null
  opponentName: string | null
  result: 'W' | 'L' | 'D' | null
  elo: number
  delta: number
  noShow: boolean
}

export interface EloHistory {
  startingElo: number
  points: EloPoint[]
  phases: {
    phaseId: number
    phaseNumber: number
    name: string
    kFactor: number
    firstIndex: number
    lastIndex: number
  }[]
}

export type MatchRowStatus = 'Confirmed' | 'AwaitingConfirmation' | 'Disputed'

export interface MatchRow {
  matchId: number
  playedAt: string | null
  opponentId: number
  opponentName: string
  opponentFaction: string | null
  /** The dispositions picked for that battle (null for no-shows and older games). */
  opponentDisposition: ForceDisposition | null
  myDisposition: ForceDisposition | null
  result: 'W' | 'L' | 'D'
  myVp: number
  opponentVp: number
  eloDelta: number | null
  leaguePoints: number | null
  battleReportUrl: string | null
  status: MatchRowStatus
  noShow: boolean
  noShowWasMe: boolean
  submittedByMe: boolean
  canConfirm: boolean
  autoConfirmsAt: string | null
}

export interface PhaseMatches {
  phaseId: number
  phaseNumber: number
  name: string
  pointsLimit: number
  status: PhaseStatus
  wins: number
  losses: number
  draws: number
  leaguePoints: number
  eloChange: number
  matches: MatchRow[]
}

export interface NextUpMatch {
  matchId: number
  phaseId: number
  phaseName: string
  pointsLimit: number
  opponentId: number
  opponentName: string
  opponentFaction: string | null
  /** From each roster: the defaults when entering the result. */
  opponentDisposition: ForceDisposition | null
  myDisposition: ForceDisposition | null
  canSubmit: boolean
}

export interface PlayerMatches {
  nextUp: NextUpMatch | null
  phases: PhaseMatches[]
}

export interface CurrentRoster {
  faction: string | null
  forceDisposition: ForceDisposition | null
  listText: string | null
  listUrl: string | null
  totalPoints: number | null
  pointsLimit: number | null
  phaseId: number | null
  phaseName: string | null
  updatedAt: string | null
  canEdit: boolean
  lockReason: string | null
}

export interface UsedRoster {
  faction: string
  forceDisposition: ForceDisposition | null
  listText: string | null
  listUrl: string | null
  totalPoints: number
  phases: string[]
  firstUsed: string | null
  lastUsed: string | null
  label: 'Current' | 'Retired'
}

export interface PlayerRosters {
  current: CurrentRoster
  history: UsedRoster[]
}

export interface PaintPhoto {
  id: string
  url: string
  uploadedAt: string | null
}

export interface PaintPhase {
  phaseId: number
  phaseNumber: number
  name: string
  pointsLimit: number
  status: PhaseStatus
  before: PaintPhoto | null
  after: PaintPhoto | null
  pointsAwarded: number | null
  maxPoints: number
  notes: string | null
  paintStatus: string
  canUpload: boolean
  /** When uploads close: the phase's last "play by" deadline (UTC). Null when a manager ends the phase by hand. */
  uploadsCloseAt: string | null
}

const playerPath = (leagueId: number, playerId: number) =>
  `/leagues/${leagueId}/players/${playerId}`

export const getLeague = (leagueId: number) => apiGet<LeagueDetail>(`/leagues/${leagueId}`)
export const getPlayers = (leagueId: number) =>
  apiGet<PlayerListItem[]>(`/leagues/${leagueId}/players`)
export const getPlayerSummary = (leagueId: number, playerId: number) =>
  apiGet<PlayerSummary>(playerPath(leagueId, playerId))
export const getEloHistory = (leagueId: number, playerId: number) =>
  apiGet<EloHistory>(`${playerPath(leagueId, playerId)}/elo-history`)
export const getPlayerMatches = (leagueId: number, playerId: number) =>
  apiGet<PlayerMatches>(`${playerPath(leagueId, playerId)}/matches`)
export const getPlayerRosters = (leagueId: number, playerId: number) =>
  apiGet<PlayerRosters>(`${playerPath(leagueId, playerId)}/rosters`)
export const getPlayerPainting = (leagueId: number, playerId: number) =>
  apiGet<PaintPhase[]>(`${playerPath(leagueId, playerId)}/painting`)

// ---------- Matches page (every game in a league, by phase and round) ----------

export type LeagueMatchState = 'NotPlayed' | 'AwaitingConfirmation' | 'Disputed' | 'Confirmed'

export interface PlayerRef {
  playerId: number
  displayName: string
  isMe: boolean
}

/** A list is pasted text, a link, or both. */
export interface MatchRoster {
  detachment: string | null
  listText: string | null
  listUrl: string | null
  totalPoints: number
}

/** One player in a game: the army taken to it once a result is in, before that their roster for the phase. */
export interface MatchSide extends PlayerRef {
  faction: string | null
  forceDisposition: ForceDisposition | null
  /** Only once a result has been entered. */
  vp: number | null
  /** This player didn't show up. */
  noShow: boolean
  roster: MatchRoster | null
}

export interface LeagueMatch {
  matchId: number
  state: LeagueMatchState
  isMine: boolean
  noShow: boolean
  /** Null on a draw or before a result. */
  winnerId: number | null
  submittedById: number | null
  playedAt: string | null
  autoConfirmsAt: string | null
  battleReportUrl: string | null
  player1: MatchSide
  player2: MatchSide
}

export interface MatchRound {
  phaseId: number
  phaseNumber: number
  phaseName: string
  pointsLimit: number
  roundNumber: number
  /** Date only ("2026-12-02"). */
  startsOn: string | null
  /** The "play by" deadline (UTC). */
  playBy: string | null
  matches: LeagueMatch[]
  byes: PlayerRef[]
}

export interface LeagueMatches {
  leagueId: number
  leagueName: string
  leagueStatus: LeagueStatus
  /** The earliest round of the active phase with a game still open; null when nothing is being played. */
  current: MatchRound | null
  /** Every earlier round, newest first. */
  rounds: MatchRound[]
  /** Games with a result entered, across `rounds`. */
  playedCount: number
}

export const getLeagueMatches = (leagueId: number) =>
  apiGet<LeagueMatches>(`/leagues/${leagueId}/matches`)

// ---------- Actions (your own player only; the API checks) ----------

/** `list` is plain text, or a single https:// link. */
export const updateRoster = (
  leagueId: number,
  faction: string,
  totalPoints: number,
  list: string,
  forceDisposition: ForceDisposition,
) => apiPut<void>(`/leagues/${leagueId}/roster`, { faction, totalPoints, list, forceDisposition })
export const submitResult = (
  matchId: number,
  myVp: number,
  opponentVp: number,
  battleReportUrl: string | null,
  myDisposition: ForceDisposition | null = null,
  opponentDisposition: ForceDisposition | null = null,
) =>
  apiPost<void>(`/matches/${matchId}/result`, {
    myVp,
    opponentVp,
    battleReportUrl,
    myDisposition,
    opponentDisposition,
  })
export const reportNoShow = (matchId: number) => apiPost<void>(`/matches/${matchId}/no-show`)
export const confirmMatch = (matchId: number) => apiPost<void>(`/matches/${matchId}/confirm`)
export const disputeMatch = (matchId: number, reason: string | null) =>
  apiPost<void>(`/matches/${matchId}/dispute`, { reason })

export const MAX_PHOTO_BYTES = 10 * 1024 * 1024
export function uploadPaintPhoto(
  leagueId: number,
  phaseId: number,
  slot: 'before' | 'after',
  file: File,
) {
  const form = new FormData()
  form.append('photo', file)
  return apiUpload<PaintPhoto>(`/leagues/${leagueId}/phases/${phaseId}/painting/${slot}`, form)
}

// ---------- Notifications (the bell) ----------

export interface NotificationItem {
  id: number
  type: string
  /** Action: confirm or dispute the match to clear it. Read: mark as read to clear it. */
  kind: 'Action' | 'Read'
  title: string
  message: string
  leagueId: number
  leagueName: string
  matchId: number | null
  phaseId: number | null
  createdAt: string
  autoConfirmsAt: string | null
  canConfirm: boolean
  canDispute: boolean
  /** Start-of-phase request: clears when the before photo for `phaseId` is uploaded. */
  uploadBeforePhoto: boolean
  /** The player may decline it (only the before-photo request). */
  canIgnore: boolean
  /** League invite: answer with acceptInvite / declineInvite(inviteId). */
  inviteId: number | null
  canAnswerInvite: boolean
}

export interface NotificationList {
  actionCount: number
  unreadCount: number
  hasAny: boolean
  items: NotificationItem[]
}

export const getNotifications = () => apiGet<NotificationList>('/notifications')
export const getNotificationCount = () =>
  apiGet<{ actionCount: number; unreadCount: number; hasAny: boolean }>('/notifications/count')
export const markNotificationRead = (id: number) => apiPost<void>(`/notifications/${id}/read`)
export const ignoreNotification = (id: number) => apiPost<void>(`/notifications/${id}/ignore`)

// ---------- My leagues ----------

export interface MyNextUp {
  matchId: number
  opponentId: number
  opponentName: string
  opponentFaction: string | null
  opponentDisposition: ForceDisposition | null
}

export interface MyActiveLeague {
  leagueId: number
  name: string
  status: LeagueStatus
  role: MemberRole
  playerId: number
  phaseNumber: number | null
  phaseCount: number
  pointsLimit: number | null
  startDate: string | null
  rank: number
  playerCount: number
  elo: number
  eloChangeThisPhase: number
  leaguePoints: PlayerSummary['leaguePoints']
  record: PlayerSummary['record']
  /** null = not paired yet */
  nextUp: MyNextUp | null
  /** A result is waiting for you to confirm or dispute. */
  resultToConfirm: boolean
  /** False: a league of rounds only. */
  usesPhases: boolean
  currentRound: RoundInfo | null
  /** Start date of the next round that hasn't started (any phase); shown when you aren't paired. */
  nextRoundStartsOn: string | null
}

export interface MyArchivedLeague {
  leagueId: number
  name: string
  role: MemberRole
  playerId: number
  startDate: string | null
  endDate: string | null
  rank: number
  playerCount: number
  elo: number
  record: PlayerSummary['record']
  winnerId: number | null
  winnerName: string | null
  isChampion: boolean
}

/** A league a site admin manages but doesn't play in (an admin manages every league): no personal stats. */
export interface MyManagedLeague {
  leagueId: number
  name: string
  status: LeagueStatus
  phaseNumber: number | null
  phaseCount: number
  pointsLimit: number | null
  startDate: string | null
  endDate: string | null
  playerCount: number
  /** False: a league of rounds only. */
  usesPhases: boolean
}

export interface MyLeagues {
  active: MyActiveLeague[]
  archived: MyArchivedLeague[]
  /** Site admins only: every league they don't play in. Running and upcoming first, then finished. */
  managed: MyManagedLeague[]
}

export const getMyLeagues = () => apiGet<MyLeagues>('/me/leagues')

// ---------- Admin (site admins only) ----------

/** A league on the Admin page. endDate: the league's own, else its last phase's. */
export interface AdminLeague {
  id: number
  name: string
  status: LeagueStatus
  startDate: string | null
  endDate: string | null
  playerCount: number
  managers: string[]
  phaseCount: number
  currentPhaseNumber: number | null
  /** False: a league of rounds only (it has one phase, which pages don't show). */
  usesPhases: boolean
}

export interface AdminPlayerLeague {
  leagueId: number
  name: string
  status: LeagueStatus
  role: MemberRole
}

/** An account on the Admin page (deleted accounts aren't listed). */
export interface AdminPlayer {
  id: number
  displayName: string
  email: string
  isAdmin: boolean
  isYou: boolean
  joinedAt: string
  lastSignInAt: string | null
  leagues: AdminPlayerLeague[]
}

/** One phase of a new league. */
export interface CreatePhaseRequest {
  pointsLimit: number
  rounds: number
  winPoints: number
  drawPoints: number
  lossPoints: number
  maxPaintPoints: number
  eloKFactor: number
}

/**
 * The API draws every round from startDate: rounds follow on, roundLengthDays each, and must be played by 11:59 PM on
 * their last day in timeZone (the browser's, e.g. "America/New_York"). Without phases, send exactly one phase.
 */
export interface CreateLeagueRequest {
  name: string
  gameSystem: string
  startDate: string
  startingElo: number
  managerPlayerId: number | null
  usesPhases: boolean
  roundLengthDays: number
  /** Pairings: round robin until the first phase at this points limit, then Swiss (ignored without phases). */
  swissFromPoints: number
  timeZone: string
  phases: CreatePhaseRequest[]
}

/** url is a site path ("/reset-password?…"); shown once. */
export interface PasswordResetLink {
  url: string
  expiresAt: string
  signedOut: boolean
}

export const getAdminLeagues = () => apiGet<AdminLeague[]>('/admin/leagues')
export const createLeague = (request: CreateLeagueRequest) =>
  apiPost<AdminLeague>('/admin/leagues', request)
export const deleteLeague = (id: number) => apiDelete(`/admin/leagues/${id}`)
export const getAdminPlayers = () => apiGet<AdminPlayer[]>('/admin/players')
export const setSiteAdmin = (playerId: number, isAdmin: boolean) =>
  apiPut<AdminPlayer>(`/admin/players/${playerId}/admin`, { isAdmin })
export const setLeagueRole = (playerId: number, leagueId: number, role: MemberRole) =>
  apiPut<AdminPlayer>(`/admin/players/${playerId}/leagues/${leagueId}/role`, { role })
export const createPasswordReset = (playerId: number, signOutEverywhere: boolean) =>
  apiPost<PasswordResetLink>(`/admin/players/${playerId}/password-reset`, { signOutEverywhere })
export const deletePlayer = (playerId: number) => apiDelete(`/admin/players/${playerId}`)

/** From a reset link: sets the new password. Returns the account's email for signing in. */
export const resetPassword = (userId: string, token: string, password: string) =>
  apiPost<{ email: string }>('/auth/reset-password', { userId, token, password })

// ---------- Manage page (a league's managers and site admins; Back/LeagueApi/Contracts/ManageContracts.cs) ----------

export interface ManagePhase {
  id: number
  phaseNumber: number
  name: string
  pointsLimit: number
  maxPaintPoints: number
  status: PhaseStatus
  /** When photos stop being accepted (UTC); null when a manager ends the phase by hand. */
  uploadsCloseAt: string | null
}

/** One player's painting for the phase. pointsAwarded null: not scored yet. Photos load from /api/photos/{id}. */
export interface ManagePaintRow {
  playerId: number
  displayName: string
  beforePhotoId: string | null
  afterPhotoId: string | null
  pointsAwarded: number | null
  awardedAt: string | null
}

export interface ManagePainting {
  phase: ManagePhase
  players: ManagePaintRow[]
}

/** Points is signed: negative for a deduction, positive for a reward. */
export interface ManageAdjustment {
  id: number
  createdAt: string
  playerId: number
  playerName: string
  points: number
  reason: string
  issuedByName: string
  revoked: boolean
}

export interface PairingPlayer {
  playerId: number
  displayName: string
  rank: number
  leaguePoints: number
  /** Wins as on the Player page (wins by default included). */
  wins: number
  elo: number
}

/** A round of the league. leagueRound counts through every phase (round 8 of 16). */
export interface PairingSlot {
  leagueRound: number
  phaseId: number
  phaseNumber: number
  roundNumber: number
  pointsLimit: number
  startsOn: string | null
  playBy: string | null
}

/** byePlayerId: the one player with no game, when there is exactly one. */
export interface PairingRound {
  slot: PairingSlot
  games: { player1Id: number; player2Id: number }[]
  byePlayerId: number | null
}

/** A game of the round the next Swiss round waits for. */
export interface PairingOpenGame {
  matchId: number
  player1Id: number
  player2Id: number
  state: 'Entered' | 'NotPlayed' | 'Disputed'
}

/**
 * The league's pairing plan: round robin until swissStartRound, then Swiss (past the last round: round robin
 * throughout). Pairing happens by itself on the server. Round numbers are leagueRound values; nextRound is the first
 * round that hasn't started. futureRounds: round-robin rounds drawn ahead. waitingOnRound: the started round the next
 * Swiss round (nextSwissRound) waits for, with its games still open.
 */
export interface PairingPlan {
  usesPhases: boolean
  swissFromPoints: number
  swissStartRound: number
  defaultSwissStartRound: number
  changed: boolean
  rounds: PairingSlot[]
  nextRound: number | null
  canChangePlan: boolean
  futureRounds: PairingRound[]
  nextSwissRound: number | null
  waitingOnRound: number | null
  waitingOnGames: number
  openGames: PairingOpenGame[]
  players: PairingPlayer[]
}

/**
 * A disputed result on the Disputes tab. resultType "Played": VP as entered (winnerId null for a draw); "NoShow":
 * noShowPlayerId didn't turn up, by enteredBy's report. disputedAt/reason are null for disputes made before the
 * dispute details were stored. holdsUpSwiss: the next Swiss round waits for this game.
 */
export interface ManageDispute {
  matchId: number
  round: PairingSlot | null
  player1Id: number
  player1Name: string
  player2Id: number
  player2Name: string
  resultType: 'Played' | 'NoShow'
  player1VP: number | null
  player2VP: number | null
  winnerId: number | null
  noShowPlayerId: number | null
  enteredById: number | null
  enteredByName: string | null
  enteredAt: string | null
  disputedById: number | null
  disputedByName: string | null
  disputedAt: string | null
  reason: string | null
  mission: string | null
  battleReportUrl: string | null
  holdsUpSwiss: boolean
}

export type DisputeRemedy = 'Keep' | 'Change' | 'NoShow' | 'Void'
export const SETTLE_MESSAGE_MAX = 280

export interface RulesVersion {
  version: number
  fileName: string
  markdown: string
  publishedAt: string
  publishedByName: string
}

export const ADJUST_MAX_POINTS = 10
export const ADJUST_REASON_MAX = 140
export const RULES_MAX_BYTES = 200 * 1024

const managePath = (leagueId: number) => `/leagues/${leagueId}/manage`

export const getManagePainting = (leagueId: number) =>
  apiGet<ManagePainting>(`${managePath(leagueId)}/painting`)
/** Where a photo (by id, as the Manage page gets them) is served. */
export const photoUrl = (id: string) => `/api/photos/${id}`

export const awardPaintPoints = (leagueId: number, playerId: number, phaseId: number, points: number) =>
  apiPut<ManagePaintRow>(`${managePath(leagueId)}/painting/${playerId}`, { phaseId, points })
export const getAdjustments = (leagueId: number) =>
  apiGet<ManageAdjustment[]>(`${managePath(leagueId)}/adjustments`)
export const adjustPoints = (leagueId: number, playerId: number, points: number, reason: string) =>
  apiPost<ManageAdjustment>(`${managePath(leagueId)}/adjustments`, { playerId, points, reason })
export const getPairings = (leagueId: number) => apiGet<PairingPlan>(`${managePath(leagueId)}/pairings`)
/** null: back to the league setting. Rounds that haven't started are drawn again. */
export const setPairingPlan = (leagueId: number, swissStartRound: number | null) =>
  apiPut<PairingPlan>(`${managePath(leagueId)}/pairings/plan`, { swissStartRound })
/** A manager records that a player didn't turn up for a game nobody has entered; confirmed at once. */
export const recordNoShow = (leagueId: number, matchId: number, absentPlayerId: number) =>
  apiPost<PairingPlan>(`${managePath(leagueId)}/matches/${matchId}/no-show`, { absentPlayerId })
export const getDisputes = (leagueId: number) => apiGet<ManageDispute[]>(`${managePath(leagueId)}/disputes`)
/** Settles a dispute; returns the disputes still open. Change needs both VP, NoShow the absent player. */
export const settleDispute = (
  leagueId: number,
  matchId: number,
  settle: { remedy: DisputeRemedy; player1VP?: number; player2VP?: number; absentPlayerId?: number; message?: string },
) => apiPost<ManageDispute[]>(`${managePath(leagueId)}/disputes/${matchId}`, settle)
export const publishRules = (leagueId: number, fileName: string, markdown: string, notify: boolean) =>
  apiPost<RulesVersion>(`${managePath(leagueId)}/rules`, { fileName, markdown, notify })
/** The league's current rules; undefined (204) when none have been published. Any signed-in user. */
export const getRules = (leagueId: number) => apiGet<RulesVersion | undefined>(`/leagues/${leagueId}/rules`)
