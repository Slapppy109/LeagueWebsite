<script setup lang="ts">
import { computed } from 'vue'
import type { LeagueDetail, PlayerSummary } from '@/api/client'
import PhaseSteps from '@/components/PhaseSteps.vue'
import {
  armyLine,
  elo,
  eloChange,
  initials,
  recordLabel,
  recordText,
  shortDate,
} from '@/utils/format'

// Name and army on top, then the season stats in a fixed grid, so every player's card has the same layout.
// Rank and league points (what the standings go by) are the highlighted pair.
const props = defineProps<{ summary: PlayerSummary; league: LeagueDetail }>()

const lp = computed(() => {
  const p = props.summary.leaguePoints
  const parts = [`${p.fromMatches}`]
  if (p.fromPainting) parts.push(`+ ${p.fromPainting} paint`)
  if (p.fromAdjustments)
    parts.push(`${p.fromAdjustments < 0 ? '−' : '+'} ${Math.abs(p.fromAdjustments)}`)
  // Nothing to break down: say where the points came from instead of repeating the total.
  return parts.length === 1 ? 'from matches' : parts.join(' ')
})

// The draw count only shows once there is a draw.
const record = computed(() => recordText(props.summary.record))
const recordSub = computed(() => recordLabel(props.summary.record.draws > 0))

const phase = computed(() => props.summary.currentPhase)
// A league without phases is followed round by round.
const round = computed(() => (props.league.usesPhases ? null : props.league.currentRound))
</script>

<template>
  <section class="player-card card">
    <div class="identity">
      <img v-if="summary.avatarUrl" :src="summary.avatarUrl" alt="" class="avatar" />
      <div v-else class="avatar" aria-hidden="true">{{ initials(summary.displayName) }}</div>
      <div class="names">
        <h1>{{ summary.displayName }}</h1>
        <p>
          {{ armyLine(summary.faction, summary.forceDisposition) || 'No roster yet' }}
          <span v-if="summary.role === 'Manager'" class="pill pill-warn">League manager</span>
        </p>
      </div>
    </div>

    <dl class="stats" aria-label="Season stats">
      <div class="stat stat-rank">
        <dt>Rank</dt>
        <dd class="value">{{ summary.rank ? `#${summary.rank}` : '—' }}</dd>
        <dd class="sub">of {{ summary.playerCount }} players</dd>
      </div>
      <div class="stat stat-lp">
        <dt><span class="long">League points</span><span class="short">Points</span></dt>
        <dd class="value">{{ summary.leaguePoints.total }}</dd>
        <dd class="sub">{{ lp }}</dd>
      </div>
      <div class="stat">
        <dt>Record</dt>
        <dd class="value">{{ record }}</dd>
        <dd class="sub">
          {{ recordSub
          }}<template v-if="summary.record.winsByDefault">
            · {{ summary.record.winsByDefault }} by default</template
          >
        </dd>
      </div>
      <div class="stat">
        <dt>Elo</dt>
        <dd class="value">{{ elo(summary.elo) }}</dd>
        <dd class="sub">
          {{ eloChange(summary.eloChangeThisPhase) }}
          {{ league.usesPhases ? 'this phase' : 'so far' }}
        </dd>
      </div>
      <div v-if="phase && round" class="stat stat-phase">
        <dt>Round</dt>
        <dd class="value">{{ round.roundNumber }} of {{ round.roundCount }}</dd>
        <dd class="sub">
          <template v-if="round.playBy">Play by {{ shortDate(round.playBy) }} · </template
          >{{ phase.pointsLimit }} pts
        </dd>
      </div>
      <div v-else-if="phase" class="stat stat-phase">
        <dt v-if="league.usesPhases">
          Phase {{ phase.phaseNumber }} of {{ league.phases.length }}
        </dt>
        <dt v-else>Points limit</dt>
        <dd class="value">{{ phase.pointsLimit }} pts</dd>
        <dd v-if="league.usesPhases" class="steps">
          <PhaseSteps :count="league.phases.length" :current="phase.phaseNumber" />
        </dd>
        <dd class="sub">
          {{ summary.gamesThisPhase }} game{{ summary.gamesThisPhase === 1 ? '' : 's' }} played
        </dd>
      </div>
    </dl>
  </section>
</template>

<style scoped>
.player-card {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.identity {
  display: flex;
  align-items: center;
  gap: 0.875rem;
  flex: 0 1 auto;
  min-width: 0;
}

.avatar {
  width: 3.5rem;
  height: 3.5rem;
  border-radius: 50%;
  object-fit: cover;
  background: var(--avatar-bg);
  color: var(--avatar-text);
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 1.3rem;
  font-weight: 700;
  flex-shrink: 0;
}

.names {
  min-width: 0;
}

h1 {
  margin: 0;
  font-size: 2.1rem;
  line-height: 1.2;
  overflow-wrap: anywhere;
}

.names p {
  margin: 0.15rem 0 0;
  color: var(--text-muted);
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
}

.stats {
  display: grid;
  grid-template-columns: repeat(5, minmax(0, 1fr));
  gap: 0.5rem;
  min-width: 0;
  margin: 0;
}

/* Tablets: three across. Phones: two across, the phase box under them at full width. */
@media (max-width: 900px) {
  .stats {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

.stat {
  min-width: 0;
  background: var(--bg);
  border-radius: 10px;
  padding: 0.625rem 0.875rem;
}

.stat dt {
  font-size: 0.7rem;
  text-transform: uppercase;
  letter-spacing: 0.06em;
  color: var(--text-muted);
}

.stat dd {
  margin: 0;
}

.value {
  font-size: 1.75rem;
  font-weight: 700;
  line-height: 1.2;
  font-variant-numeric: tabular-nums;
}

.sub {
  font-size: 0.75rem;
  color: var(--text-muted);
}

.steps {
  margin: 0.3rem 0 0.25rem !important;
}

/* Rank and league points (what the standings go by) are the highlighted pair; colours and their dark-theme
   versions come from palette.css (--stat-rank-*, --stat-points-*). */
.stat-rank {
  background: var(--stat-rank-bg);
  box-shadow: inset 0 0 0 1px var(--stat-rank-border);
}

.stat-rank dt {
  color: var(--stat-rank-label);
}

.stat-rank .value {
  color: var(--stat-rank-value);
}

.stat-rank .sub {
  color: var(--stat-rank-sub);
}

.stat-lp {
  background: var(--stat-points-bg);
}

.stat-lp dt,
.stat-lp .value,
.stat-lp .sub {
  color: var(--stat-points-text);
}

@media (max-width: 720px) {
  h1 {
    font-size: 1.7rem;
  }
}

/* Phones: a compact card, so the tabs and the result form start near the top of the screen. One row of four
   stats without their detail lines; the phase is left out (the Matches tab and My leagues show it). */
.short {
  display: none;
}

@media (max-width: 560px) {
  .player-card {
    gap: 0.75rem;
    padding: 0.875rem;
  }

  .avatar {
    width: 2.5rem;
    height: 2.5rem;
    font-size: 0.95rem;
  }

  .names p {
    font-size: 0.9rem;
  }

  .stats {
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 0.375rem;
  }

  .stat {
    padding: 0.4rem 0.5rem;
    border-radius: 8px;
  }

  .stat dt {
    font-size: 0.62rem;
    letter-spacing: 0.04em;
  }

  .value {
    font-size: 1.35rem;
    white-space: nowrap;
  }

  .sub,
  .stat-phase {
    display: none;
  }

  .long {
    display: none;
  }

  .short {
    display: inline;
  }
}
</style>
