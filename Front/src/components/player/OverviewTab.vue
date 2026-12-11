<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import type { EloHistory, LeagueDetail, MatchRow, PlayerMatches, PlayerSummary } from '@/api/client'
import { armyLine, eloChange, shortDate, signed } from '@/utils/format'
import EloChart from './EloChart.vue'
import { rowLabel } from './results'

const props = defineProps<{
  league: LeagueDetail
  summary: PlayerSummary
  history: EloHistory
  matches: PlayerMatches
}>()
const emit = defineEmits<{ showMatches: []; showPainting: [] }>()

const allRows = computed(() => props.matches.phases.flatMap((p) => p.matches))
const recent = computed(() => allRows.value.slice(0, 3))
const matchesById = computed(
  () => new Map<number, MatchRow>(allRows.value.map((m) => [m.matchId, m])),
)

const glance = computed(() => props.summary.atAGlance)
const rosterLabel = computed(() => (glance.value.roster.canEdit ? 'Unlocked' : 'Locked'))
const phaseName = computed(() => props.summary.currentPhase?.name ?? 'Painting')
</script>

<template>
  <div class="overview">
    <section class="card">
      <div class="card-head">
        <h2>Elo history</h2>
        <span class="card-note"
          ><span class="hint-hover">Hover</span><span class="hint-touch">Tap</span> a game for
          details · No-shows don't change Elo</span
        >
      </div>
      <EloChart
        v-if="history.points.length > 1"
        :history="history"
        :start-date="league.startDate"
        :active-phase-id="league.currentPhaseId"
        :matches-by-id="matchesById"
      />
      <p v-else class="muted">No confirmed games yet. The chart starts after the first one.</p>
    </section>

    <div class="columns">
      <section class="card">
        <div class="card-head">
          <h2>Recent matches</h2>
          <button
            v-if="allRows.length"
            type="button"
            class="link-button"
            @click="emit('showMatches')"
          >
            All {{ allRows.length }} matches
          </button>
        </div>
        <p v-if="!recent.length" class="muted">No games yet.</p>
        <div v-else class="table-scroll">
          <table class="data-table recent">
            <tbody>
              <tr v-for="m in recent" :key="m.matchId">
                <td class="date">{{ shortDate(m.playedAt) }}</td>
                <td class="who">
                  <RouterLink
                    class="hit"
                    :to="{
                      name: 'player',
                      params: { leagueId: league.id, playerId: m.opponentId },
                    }"
                  >
                    {{ m.opponentName }}
                  </RouterLink>
                  <span v-if="m.opponentFaction" class="muted">
                    · {{ armyLine(m.opponentFaction, m.opponentDisposition) }}</span
                  >
                </td>
                <td class="result">
                  <span class="pill" :class="rowLabel(m).pill">{{ rowLabel(m).text }}</span>
                </td>
                <td class="num vp">{{ m.myVp }}–{{ m.opponentVp }}</td>
                <td
                  class="num elo"
                  :class="m.eloDelta == null ? 'muted' : m.eloDelta >= 0 ? 'up' : 'down'"
                >
                  {{ m.eloDelta == null ? '—' : eloChange(m.eloDelta) }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>

      <aside class="side">
        <section class="card">
          <h2 class="side-title">At a glance</h2>
          <dl class="glance">
            <dt>Roster</dt>
            <dd>
              <span class="pill" :class="glance.roster.canEdit ? 'pill-win' : 'pill-draw'">{{
                rosterLabel
              }}</span>
            </dd>
            <!-- The reason gets the full width, so it doesn't wrap word by word beside the label. -->
            <dd v-if="summary.isMe" class="reason">{{ glance.roster.reason }}</dd>
            <dt>List</dt>
            <dd>
              <template v-if="glance.listPoints != null">
                {{ armyLine(summary.faction, summary.forceDisposition) }} ·
                {{ glance.listPoints }} /
                {{ glance.pointsLimit }}
              </template>
              <template v-else>No roster yet</template>
            </dd>
            <dt>Painting ({{ phaseName }})</dt>
            <dd>
              {{ glance.paintStatus }}
              <button
                v-if="summary.isMe && glance.paintStatus === 'Before photo needed'"
                type="button"
                class="link-button upload-now"
                @click="emit('showPainting')"
              >
                Upload now
              </button>
            </dd>
            <dt>Paint points</dt>
            <dd>{{ glance.paintPointsEarned }} of {{ glance.paintPointsMax }} so far</dd>
          </dl>
        </section>

        <!-- Only shown when there is an adjustment. -->
        <section v-if="summary.adjustments.length" class="card">
          <h2 class="side-title">Point adjustments</h2>
          <div v-for="a in summary.adjustments" :key="a.id" class="adjustment">
            <div>
              <div class="adj-reason">{{ a.reason }}</div>
              <div class="muted small">
                {{ a.phaseName }} · {{ shortDate(a.createdAt) }} · by {{ a.issuedByName }} ({{
                  a.issuedByRole
                }})
              </div>
            </div>
            <div class="adj-points" :class="a.points < 0 ? 'down' : 'up'">
              {{ signed(a.points, 0) }} LP
            </div>
          </div>
        </section>
      </aside>
    </div>
  </div>
</template>

<style scoped>
.overview {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.columns {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 23rem;
  gap: 1rem;
  align-items: start;
}

.side {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.side-title {
  margin: 0 0 0.75rem;
  font-size: 1.05rem;
}

.date {
  white-space: nowrap;
  color: var(--text-muted);
}

.glance {
  display: grid;
  grid-template-columns: auto 1fr;
  gap: 0.5rem 1rem;
  margin: 0;
  font-size: 0.9rem;
}

.glance dt {
  color: var(--text-muted);
}

.glance dd {
  margin: 0;
}

.upload-now {
  margin-left: 0.4rem;
  font-size: 0.85rem;
}

.glance .reason {
  grid-column: 1 / -1;
  margin-top: -0.35rem;
  font-size: 0.8rem;
  color: var(--text-muted);
}

/* "Hover" with a mouse, "Tap" on a touch screen. */
.hint-touch {
  display: none;
}

@media (hover: none) {
  .hint-hover {
    display: none;
  }

  .hint-touch {
    display: inline;
  }
}

.adjustment {
  display: flex;
  justify-content: space-between;
  gap: 0.75rem;
  padding: 0.5rem 0;
  border-top: 1px solid var(--border);
}

.adjustment:first-of-type {
  border-top: none;
  padding-top: 0;
}

.adj-reason {
  font-weight: 600;
  font-size: 0.9rem;
}

.adj-points {
  font-weight: 700;
  white-space: nowrap;
}

.small {
  font-size: 0.8rem;
}

@media (max-width: 900px) {
  .columns {
    grid-template-columns: minmax(0, 1fr);
  }
}

/* Phones: each game becomes two lines (date and opponent, then result, score and Elo) instead of a wide table. */
@media (max-width: 720px) {
  .recent,
  .recent tbody {
    display: block;
  }

  .recent tr {
    display: grid;
    grid-template-columns: auto minmax(0, 1fr) auto auto;
    grid-template-areas:
      'date who who who'
      'result result vp elo';
    align-items: center;
    gap: 0.35rem 0.75rem;
    padding: 0.6rem 0;
    border-bottom: 1px solid var(--border);
  }

  .recent tr:last-child {
    border-bottom: none;
  }

  .recent td {
    display: block;
    padding: 0;
    border: none;
  }

  .recent .date {
    grid-area: date;
  }

  .recent .who {
    grid-area: who;
    min-width: 0;
  }

  .recent .result {
    grid-area: result;
  }

  .recent .vp {
    grid-area: vp;
  }

  .recent .elo {
    grid-area: elo;
    min-width: 3rem;
  }
}
</style>
