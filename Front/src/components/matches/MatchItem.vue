<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import type { LeagueMatch, MatchSide } from '@/api/client'
import { armyLine, shortDate } from '@/utils/format'

// One game on the Matches page. In the current round it shows "vs" and where the result stands; in the history it
// shows the score. Player names link to that player's page in this league.
const props = defineProps<{
  match: LeagueMatch
  leagueId: number
  /** Shown in the current round (status pill, "vs" until confirmed). */
  current?: boolean
}>()
const emit = defineEmits<{ roster: [side: MatchSide] }>()

const sides = computed(() => [props.match.player1, props.match.player2])
const hasResult = computed(() => props.match.state !== 'NotPlayed')
// The current round only shows a score once it's confirmed; the history shows any result entered.
const showScore = computed(() =>
  props.current ? props.match.state === 'Confirmed' : hasResult.value,
)
const isDraw = computed(
  () => hasResult.value && !props.match.noShow && props.match.winnerId === null,
)
const won = (s: MatchSide) => hasResult.value && props.match.winnerId === s.playerId
const lost = (s: MatchSide) =>
  hasResult.value && props.match.winnerId !== null && props.match.winnerId !== s.playerId
const army = (s: MatchSide) => armyLine(s.faction, s.forceDisposition)
const playerLink = (s: MatchSide) => ({
  name: 'player',
  params: { leagueId: props.leagueId, playerId: s.playerId },
})

const scoreLabel = computed(() => (props.match.noShow ? 'No-show' : isDraw.value ? 'Draw' : 'VP'))

/** Where the result stands, written for the person looking at it. */
const status = computed(() => {
  const m = props.match
  const by = sides.value.find((s) => s.playerId === m.submittedById)
  const other = sides.value.find((s) => s.playerId !== m.submittedById) ?? m.player2
  switch (m.state) {
    case 'NotPlayed':
      return { text: 'Not played yet', kind: 'todo' }
    case 'Disputed':
      return { text: 'Disputed · the league manager will settle it', kind: 'todo' }
    case 'Confirmed': {
      const winner = sides.value.find((s) => s.playerId === m.winnerId)
      const text = winner ? `${winner.isMe ? 'You' : winner.displayName} won` : 'Draw'
      return { text: `Confirmed · ${text}`, kind: 'done' }
    }
    default: {
      const waiting = other.isMe
        ? 'waiting for you to confirm'
        : `waiting for ${other.displayName} to confirm`
      if (m.noShow) return { text: `No-show reported · ${waiting}`, kind: 'wait' }
      if (by && other.isMe)
        return { text: `${by.displayName} sent a result · ${waiting}`, kind: 'wait' }
      return { text: `Result sent · ${waiting}`, kind: 'wait' }
    }
  }
})

/** The line above a game in the history. */
const meta = computed(() => {
  const m = props.match
  if (m.state === 'Confirmed') return m.playedAt ? `Played ${shortDate(m.playedAt)}` : ''
  if (m.state === 'AwaitingConfirmation') return 'Result waiting for confirmation'
  if (m.state === 'Disputed') return 'Result disputed'
  return 'Not played'
})
</script>

<template>
  <li class="match" :class="{ mine: match.isMine }">
    <div class="match-top">
      <div class="tags">
        <span v-if="match.isMine" class="kicker">Your match</span>
        <span v-if="current" class="pill" :class="`status-${status.kind}`">{{ status.text }}</span>
        <span v-else-if="meta" class="muted small">{{ meta }}</span>
      </div>
      <a
        v-if="match.battleReportUrl"
        :href="match.battleReportUrl"
        target="_blank"
        rel="noopener noreferrer"
        class="report"
        >Battle report ↗<span class="visually-hidden"> (opens in a new tab)</span></a
      >
    </div>

    <div class="sides">
      <div
        v-for="(s, i) in sides"
        :key="s.playerId"
        class="side"
        :class="i === 0 ? 'left' : 'right'"
      >
        <div class="names">
          <RouterLink :to="playerLink(s)" class="name hit">{{ s.displayName }}</RouterLink>
          <span v-if="s.isMe" class="muted small">(you)</span>
          <span v-if="showScore && won(s)" class="pill result-win">Won</span>
          <span v-if="s.noShow" class="pill pill-draw">No-show</span>
        </div>
        <div class="army muted small">
          <span v-if="army(s)">{{ army(s) }} · </span>
          <button
            v-if="s.roster?.listText"
            type="button"
            class="link-button hit"
            @click="emit('roster', s)"
          >
            Roster<span class="visually-hidden"> of {{ s.displayName }}</span>
          </button>
          <a
            v-else-if="s.roster?.listUrl"
            :href="s.roster.listUrl"
            target="_blank"
            rel="noopener noreferrer"
            class="hit"
            >Roster ↗<span class="visually-hidden">
              of {{ s.displayName }} (opens in a new tab)</span
            ></a
          >
          <span v-else>No roster</span>
        </div>
      </div>

      <div class="center">
        <template v-if="showScore">
          <span class="score">
            <span class="vp" :class="{ beaten: lost(match.player1) }">{{ match.player1.vp }}</span>
            <span class="dash" aria-hidden="true">–</span>
            <span class="visually-hidden"> to </span>
            <span class="vp" :class="{ beaten: lost(match.player2) }">{{ match.player2.vp }}</span>
          </span>
          <span class="label">{{ scoreLabel }}</span>
        </template>
        <template v-else-if="!current">
          <span class="score muted" aria-hidden="true">–</span>
          <span class="label">Not played</span>
        </template>
        <span v-else class="label vs">vs</span>
      </div>
    </div>
  </li>
</template>

<style scoped>
.match {
  padding: 0.875rem 1.25rem;
  border-top: 1px solid var(--border);
}

.match.mine {
  background: var(--martian-50);
}

:root[data-theme='dark'] .match.mine {
  background: var(--night-700);
}

.match-top {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem 0.75rem;
  margin-bottom: 0.5rem;
}

.tags {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.4rem 0.6rem;
}

.kicker {
  font-size: 0.7rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--rust-700);
}

:root[data-theme='dark'] .kicker {
  color: var(--martian-400);
}

.report {
  font-size: 0.85rem;
  font-weight: 600;
}

.status-todo {
  background: var(--martian-100);
  color: var(--martian-800);
}

.status-wait {
  background: var(--status-active-bg);
  color: var(--status-active-text);
}

.status-done {
  background: var(--sea-100);
  color: var(--sea-800);
}

:root[data-theme='dark'] .status-todo {
  background: var(--martian-900);
  color: var(--martian-200);
}

:root[data-theme='dark'] .status-done {
  background: var(--sea-800);
  color: var(--sea-100);
}

.sides {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  align-items: center;
  gap: 1.25rem;
}

.side {
  grid-row: 1;
  min-width: 0;
}

.side.left {
  grid-column: 1;
}

.side.right {
  grid-column: 3;
  text-align: right;
}

.names {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 0.5rem;
}

.right .names {
  justify-content: flex-end;
}

.name {
  font-weight: 600;
  color: var(--text);
  overflow-wrap: anywhere;
}

.army {
  margin-top: 0.1rem;
}

.small {
  font-size: 0.85rem;
}

.link-button {
  padding: 0;
  border: none;
  background: none;
  color: var(--link);
  font: inherit;
  text-decoration: underline;
  cursor: pointer;
}

.link-button:hover {
  color: var(--link-hover);
}

.center {
  grid-row: 1;
  grid-column: 2;
  display: flex;
  flex-direction: column;
  align-items: center;
  text-align: center;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}

.score {
  font-size: 1.35rem;
  font-weight: 700;
  line-height: 1.2;
}

.vp.beaten {
  color: var(--text-muted);
}

.dash {
  margin: 0 0.3rem;
  color: var(--text-muted);
  font-weight: 400;
}

.label {
  font-size: 0.7rem;
  color: var(--text-muted);
  text-transform: uppercase;
  letter-spacing: 0.06em;
}

.label.vs {
  font-size: 0.8rem;
  font-weight: 600;
}

/* Phones: one line per player (name and army), with "vs" or the score on the right, instead of two cramped
   columns side by side. */
@media (max-width: 560px) {
  .sides {
    grid-template-columns: minmax(0, 1fr) auto;
    gap: 0.5rem 0.75rem;
  }

  .side.left,
  .side.right {
    grid-column: 1;
    text-align: left;
  }

  .side.right {
    grid-row: 2;
  }

  .right .names {
    justify-content: flex-start;
  }

  .center {
    grid-column: 2;
    grid-row: 1 / span 2;
  }
}

@media (max-width: 720px) {
  .match {
    padding: 0.75rem 0.875rem;
  }

  .sides {
    gap: 0.6rem;
  }

  .score {
    font-size: 1.2rem;
  }
}
</style>
