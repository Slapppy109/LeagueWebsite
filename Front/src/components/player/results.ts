import type { MatchRow } from '@/api/client'

/** Text for a result from the player's side, e.g. "Win", "Win by default", "No-show". */
export function resultText(result: 'W' | 'L' | 'D' | null, noShow: boolean): string {
  if (noShow) return result === 'W' ? 'Win by default' : 'No-show'
  return result === 'W' ? 'Win' : result === 'L' ? 'Loss' : result === 'D' ? 'Draw' : ''
}

/** CSS class for the result pill: wins are filled, losses quiet, draws outlined (see league.css). */
export function resultPill(result: 'W' | 'L' | 'D' | null, noShow: boolean): string {
  if (noShow) return result === 'W' ? 'result-win' : 'result-loss'
  return result === 'W' ? 'result-win' : result === 'L' ? 'result-loss' : 'result-draw'
}

/** What the result column shows: the result, or the match status while it isn't confirmed yet. */
export function rowLabel(row: MatchRow): { text: string; pill: string } {
  if (row.status === 'AwaitingConfirmation')
    return { text: 'Awaiting confirmation', pill: 'pill-warn' }
  if (row.status === 'Disputed') return { text: 'Disputed', pill: 'pill-loss' }
  return { text: resultText(row.result, row.noShow), pill: resultPill(row.result, row.noShow) }
}
