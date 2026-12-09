// Small wrapper around fetch for calling the .NET API.
// In development, Vite proxies /api to the API (see vite.config.ts), so paths start with /api.
// Sign-in uses an HttpOnly cookie that the browser sends automatically.

/** Error from the API. `fieldErrors` holds validation messages keyed by camelCase field name ("" = general). */
export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public fieldErrors: Record<string, string[]> = {},
  ) {
    super(message)
  }
}

interface ProblemDetails {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

function toCamelCase(key: string): string {
  const clean = key.replace(/^\$\./, '')
  return clean.charAt(0).toLowerCase() + clean.slice(1)
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const response = await fetch(`/api${path}`, {
    method,
    headers: {
      Accept: 'application/json',
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
    credentials: 'include',
  })

  if (!response.ok) {
    let message = `Request failed (${response.status})`
    const fieldErrors: Record<string, string[]> = {}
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
    } catch {
      // no JSON body
    }
    throw new ApiError(response.status, message, fieldErrors)
  }

  if (response.status === 204) {
    return undefined as T
  }
  return (await response.json()) as T
}

export const apiGet = <T>(path: string) => request<T>('GET', path)
export const apiPost = <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {})
export const apiDelete = <T = void>(path: string) => request<T>('DELETE', path)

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

export interface CreatedInvite {
  id: number
  code: string
  leagueId: number | null
  expiresAt: string
}

export type InviteStatus = 'Active' | 'Used' | 'Expired'

export interface InviteSummary {
  id: number
  leagueId: number | null
  leagueName: string | null
  createdBy: string
  createdAt: string
  expiresAt: string
  usedAt: string | null
  usedBy: string | null
  status: InviteStatus
}

export const getInviteOptions = () => apiGet<InviteOptions>('/invites/options')
export const getInvites = () => apiGet<InviteSummary[]>('/invites')
export const createInvite = (leagueId: number | null, expiresInDays: number) =>
  apiPost<CreatedInvite>('/invites', { leagueId, expiresInDays })
export const revokeInvite = (id: number) => apiDelete(`/invites/${id}`)
