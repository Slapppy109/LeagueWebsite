import {
  dispositionLabel,
  type ForceDisposition,
  type LeagueDetail,
  type RoundInfo,
} from '@/api/client'
// Small display helpers shared by the league pages.

const dayFormat = new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric' })
const dayTimeFormat = new Intl.DateTimeFormat('en-US', {
  month: 'short',
  day: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
})

/** "Nov 12" */
export function shortDate(iso: string | null | undefined): string {
  return iso ? dayFormat.format(new Date(iso)) : '—'
}

/** "Dec 11, 6:40 PM" */
export function dateTime(iso: string | null | undefined): string {
  return iso ? dayTimeFormat.format(new Date(iso)) : '—'
}

/** "Today, 2:14 PM", "Yesterday, 6:40 PM" or "Nov 26" */
export function relativeDay(iso: string): string {
  const date = new Date(iso)
  const today = new Date()
  const days = Math.round(
    (new Date(today.getFullYear(), today.getMonth(), today.getDate()).getTime() -
      new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()) /
      86_400_000,
  )
  const time = date.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })
  if (days === 0) return `Today, ${time}`
  if (days === 1) return `Yesterday, ${time}`
  return dayFormat.format(date)
}

/** Elo is shown as a whole number: 1517.3 → "1517". (The API keeps the decimals so rounding never drifts.) */
export const elo = (value: number) => String(Math.round(value))

/** An Elo change as a whole number with its sign: +11.9 → "+12", −0.4 → "0". */
export const eloChange = (value: number) => signed(Math.round(value), 0)

/** +11.9 / −8.7 (real minus sign) */
export function signed(value: number, digits = 1): string {
  const text = Math.abs(value).toFixed(digits)
  return value > 0 ? `+${text}` : value < 0 ? `−${text}` : text
}

/** Marcus Vale → MV */
export function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0]!.toUpperCase())
    .join('')
}

export function possessive(name: string): string {
  return `${name}'s`
}

const longDayFormat = new Intl.DateTimeFormat('en-US', {
  month: 'short',
  day: 'numeric',
  year: 'numeric',
  timeZone: 'UTC',
})
const dateOnlyFormat = new Intl.DateTimeFormat('en-US', {
  month: 'short',
  day: 'numeric',
  timeZone: 'UTC',
})

/** A date-only value ("2026-10-01") → "Oct 1". Read as UTC so it never shifts a day. */
export function dayOnly(value: string | null | undefined): string {
  return value ? dateOnlyFormat.format(new Date(`${value}T00:00:00Z`)) : '—'
}

/** "1 point", "3 points" */
export const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

/** A date-only value with its year: "Sep 1, 2026" */
export function longDay(value: string | null | undefined): string {
  return value ? longDayFormat.format(new Date(`${value}T00:00:00Z`)) : '—'
}

/** Two date-only values → "Jun 1 – Sep 14, 2026" (year shown once when both are in the same year). */
export function dateRange(start: string | null, end: string | null): string {
  if (!start && !end) return '—'
  if (!end) return `${dayOnly(start)} – now`
  const endText = longDayFormat.format(new Date(`${end}T00:00:00Z`))
  if (!start) return `Until ${endText}`
  const sameYear = start.slice(0, 4) === end.slice(0, 4)
  const startText = sameYear ? dayOnly(start) : longDayFormat.format(new Date(`${start}T00:00:00Z`))
  return `${startText} – ${endText}`
}

/**
 * "Necrons · Purge the Foe": a faction with its Force Disposition, the way the site shows an army everywhere.
 * Either part may be missing (older rosters have no disposition).
 */
export function armyLine(
  faction: string | null | undefined,
  disposition: ForceDisposition | null | undefined,
): string {
  return [faction, dispositionLabel(disposition)].filter(Boolean).join(' · ')
}

/**
 * The second line under a league's name (league switcher, page subtitles):
 * "Phase 2 · 1000 pts · started Nov 18", "Round 3 of 8 · play by Dec 18 · 2000 pts" (no phases),
 * "Starting soon", or a finished league's dates.
 */
export function leagueSubLine(league: LeagueDetail): string {
  if (league.status === 'Finished')
    return dateRange(league.startDate, league.endDate ?? league.phases.at(-1)?.endDate ?? null)
  const phase = league.phases.find((p) => p.id === league.currentPhaseId)
  const round = league.currentRound
  if (phase && round && !league.usesPhases) return `${roundLine(round)} · ${phase.pointsLimit} pts`
  if (phase)
    return `${league.usesPhases ? `Phase ${phase.phaseNumber} · ` : ''}${phase.pointsLimit} pts · started ${dayOnly(league.startDate)}`
  return league.status === 'Draft' ? 'Starting soon' : `Started ${dayOnly(league.startDate)}`
}

const deadlineDay = new Intl.DateTimeFormat('en-US', {
  weekday: 'short',
  month: 'short',
  day: 'numeric',
})
const deadlineTime = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit' })

/** A deadline in the viewer's time zone: "Sun, Dec 14 · 11:59 PM" */
export function deadline(iso: string): string {
  const date = new Date(iso)
  return `${deadlineDay.format(date)} · ${deadlineTime.format(date)}`
}

/** "Round 3 of 8 · play by Dec 18" */
export function roundLine(r: RoundInfo): string {
  return `Round ${r.roundNumber} of ${r.roundCount}${r.playBy ? ` · play by ${shortDate(r.playBy)}` : ''}`
}

/** "5 days left", "1 day left", "3 hours left", "Less than an hour left" or "Past the deadline" */
export function timeLeft(iso: string, now = new Date()): string {
  const ms = new Date(iso).getTime() - now.getTime()
  if (ms <= 0) return 'Past the deadline'
  const hours = Math.floor(ms / 3_600_000)
  if (hours < 1) return 'Less than an hour left'
  if (hours < 24) return `${hours} ${hours === 1 ? 'hour' : 'hours'} left`
  const days = Math.floor(hours / 24)
  return `${days} ${days === 1 ? 'day' : 'days'} left`
}

type WinLossDraw = { wins: number; losses: number; draws: number }

/** "7–2–1", or "7–2" when there are no draws to show. Lists pass one `showDraws` for every row so columns line up. */
export function recordText(r: WinLossDraw, showDraws = r.draws > 0): string {
  return showDraws ? `${r.wins}–${r.losses}–${r.draws}` : `${r.wins}–${r.losses}`
}

/** The label that goes with recordText: "W–L–D" or "W–L". */
export const recordLabel = (showDraws: boolean) => (showDraws ? 'W–L–D' : 'W–L')

/** Whether any record in a list has a draw (then the whole list shows the draw count). */
export const anyDraws = (records: WinLossDraw[]) => records.some((r) => r.draws > 0)
