<script setup lang="ts">
import { computed } from 'vue'
import type { LeagueDetail, PlayerSummary } from '@/api/client'
import { elo, initials, signed } from '@/utils/format'

// Identity and season stats in one row (wraps on narrow screens).
const props = defineProps<{ summary: PlayerSummary; league: LeagueDetail }>()

const lp = computed(() => {
  const p = props.summary.leaguePoints
  const parts = [`${p.fromMatches}`]
  if (p.fromPainting) parts.push(`+ ${p.fromPainting} paint`)
  if (p.fromAdjustments)
    parts.push(`${p.fromAdjustments < 0 ? '−' : '+'} ${Math.abs(p.fromAdjustments)}`)
  return parts.join(' ')
})

const record = computed(() => {
  const r = props.summary.record
  return `${r.wins}–${r.losses}–${r.draws}`
})

const phase = computed(() => props.summary.currentPhase)
</script>

<template>
  <section class="player-card card">
    <div class="identity">
      <img v-if="summary.avatarUrl" :src="summary.avatarUrl" alt="" class="avatar" />
      <div v-else class="avatar" aria-hidden="true">{{ initials(summary.displayName) }}</div>
      <div class="names">
        <h1>{{ summary.displayName }}</h1>
        <p>
          {{ summary.faction ?? 'No roster yet' }}
          <span v-if="summary.role === 'Manager'" class="pill pill-warn">League manager</span>
        </p>
      </div>
    </div>

    <dl class="stats" aria-label="Season stats">
      <div class="stat stat-elo">
        <dt>Elo</dt>
        <dd class="value">{{ elo(summary.elo) }}</dd>
        <dd class="sub">{{ signed(summary.eloChangeThisPhase) }} this phase</dd>
      </div>
      <div class="stat stat-rank">
        <dt>Rank</dt>
        <dd class="value">{{ summary.rank ? `#${summary.rank}` : '—' }}</dd>
        <dd class="sub">of {{ summary.playerCount }} players</dd>
      </div>
      <div class="stat">
        <dt>League points</dt>
        <dd class="value">{{ summary.leaguePoints.total }}</dd>
        <dd class="sub">{{ lp }}</dd>
      </div>
      <div class="stat">
        <dt>Record</dt>
        <dd class="value">{{ record }}</dd>
        <dd class="sub">
          W–L–D<template v-if="summary.record.winsByDefault">
            · {{ summary.record.winsByDefault }} by default</template
          >
        </dd>
      </div>
      <div v-if="phase" class="stat">
        <dt>Phase {{ phase.phaseNumber }} of {{ league.phases.length }}</dt>
        <dd class="value">{{ phase.pointsLimit }} pts</dd>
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
  flex-wrap: wrap;
  align-items: center;
  gap: 1rem 1.5rem;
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
  background: var(--rust-100);
  color: var(--rust-700);
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 1.3rem;
  font-weight: 700;
  flex-shrink: 0;
}

:root[data-theme='dark'] .avatar {
  background: var(--rust-800);
  color: var(--rust-100);
}

.names {
  min-width: 0;
}

h1 {
  margin: 0;
  font-size: 1.75rem;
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
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  flex: 999 1 40rem;
  min-width: 0;
  margin: 0;
}

.stat {
  flex: 1 1 7.5rem;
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
  font-size: 1.5rem;
  font-weight: 700;
  line-height: 1.2;
  font-variant-numeric: tabular-nums;
}

.sub {
  font-size: 0.75rem;
  color: var(--text-muted);
}

.stat-elo {
  background: var(--asphalt-500);
}

.stat-elo dt {
  color: var(--mud-200);
}

.stat-elo .value {
  color: #ffffff;
}

.stat-elo .sub {
  color: var(--martian-300);
}

:root[data-theme='dark'] .stat-elo {
  background: var(--night-700);
}

.stat-rank {
  background: var(--martian-100);
}

.stat-rank dt,
.stat-rank .value,
.stat-rank .sub {
  color: var(--martian-800);
}

:root[data-theme='dark'] .stat-rank {
  background: var(--martian-900);
}

:root[data-theme='dark'] .stat-rank dt,
:root[data-theme='dark'] .stat-rank .value,
:root[data-theme='dark'] .stat-rank .sub {
  color: var(--martian-200);
}

@media (max-width: 720px) {
  h1 {
    font-size: 1.4rem;
  }

  /* Two stats per row on phones. */
  .stats {
    display: grid;
    grid-template-columns: 1fr 1fr;
  }

  .stat:last-child:nth-child(odd) {
    grid-column: 1 / -1;
  }
}
</style>
