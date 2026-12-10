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

/** 1517.3 → "1517.3" */
export const elo = (value: number) => value.toFixed(1)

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
