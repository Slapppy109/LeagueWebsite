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
const phaseName = computed(() => props.summary.currentPhase?.name)

/** The letter in the phone list's result circle: W, L, D, W* for a win by default, or … while unconfirmed. */
function resultLetter(m: MatchRow): string {
  if (m.status === 'AwaitingConfirmation' || m.status === 'Disputed') return '…'
  if (m.noShow) return m.result === 'W' ? 'W*' : 'L'
  return m.result
}
</script>

<template>
  <div class="overview">
    <section class="card">
      <div class="card-head">
        <h2>Elo history</h2>
        <span class="card-note"
          ><span class="hint-hover">Hover</span><span class="hint-touch">Tap</span> a game for
          details<span class="wide-note"> · No-shows don't change Elo</span></span
        >
      </div>
      <EloChart
        v-if="history.points.length > 1"
        :history="history"
        :start-date="league.startDate"
        :active-phase-id="league.currentPhaseId"
        :matches-by-id="matchesById"
        :show-phases="league.usesPhases"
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
            <span class="wide-note">All {{ allRows.length }} matches</span
            ><span class="phone-note">See all</span>
          </button>
        </div>
        <p v-if="!recent.length" class="muted">No games yet.</p>
        <!-- Phones: one line per game with the result as a letter, as in the phone mockup. -->
        <ul v-if="recent.length" class="recent-phone">
          <li v-for="m in recent" :key="m.matchId">
            <span class="result-dot" :class="rowLabel(m).pill" :title="rowLabel(m).text">{{
              resultLetter(m)
            }}</span>
            <span class="middle">
              <RouterLink
                class="opp hit"
                :to="{
                  name: 'player',
                  params: { leagueId: league.id, playerId: m.opponentId },
                }"
                >{{ m.opponentName }}</RouterLink
              >
              <span class="muted small"
                >{{ shortDate(m.playedAt) }} · {{ m.myVp }}–{{ m.opponentVp }} VP</span
              >
            </span>
            <span class="right">
              <span
                class="elo"
                :class="m.eloDelta == null ? 'muted' : m.eloDelta >= 0 ? 'up' : 'down'"
                >{{ m.eloDelta == null ? '—' : eloChange(m.eloDelta) }}</span
              >
              <span v-if="m.leaguePoints != null" class="muted small"
                >+{{ m.leaguePoints }} LP</span
              >
            </span>
          </li>
        </ul>
        <div v-if="recent.length" class="table-scroll recent-wide">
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
                <span class="wide-note"
                  >{{ armyLine(summary.faction, summary.forceDisposition) }} · </span
                >{{ glance.listPoints }} / {{ glance.pointsLimit }}
              </template>
              <template v-else>No roster yet</template>
            </dd>
            <!-- A league without phases has no painting: it's followed round by round. -->
            <template v-if="!league.usesPhases">
              <dt>Round</dt>
              <dd v-if="league.currentRound">
                {{ league.currentRound.roundNumber }} of {{ league.currentRound.roundCount
                }}<template v-if="league.currentRound.playBy">
                  · play by {{ shortDate(league.currentRound.playBy) }}</template
                >
              </dd>
              <dd v-else>Not started</dd>
            </template>
            <template v-else>
              <dt>
                Painting<span v-if="phaseName" class="wide-note"> ({{ phaseName }})</span>
              </dt>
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
              <dd>
                {{ glance.paintPointsEarned }} of {{ glance.paintPointsMax
                }}<span class="wide-note"> so far</span>
              </dd>
            </template>
          </dl>
        </section>

        <!-- Only shown when there is an adjustment. -->
        <section v-if="summary.adjustments.length" class="card">
          <h2 class="side-title">Point adjustments</h2>
          <div v-for="a in summary.adjustments" :key="a.id" class="adjustment">
            <div>
              <div class="adj-reason">{{ a.reason }}</div>
              <div class="muted small">
                <template v-if="league.usesPhases">{{ a.phaseName }} · </template
                >{{ shortDate(a.createdAt) }} · by {{ a.issuedByName }} ({{ a.issuedByRole }})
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

/* ---- Phone list of recent games (hidden on wider screens, where the table shows) ---- */
.recent-phone,
.phone-note {
  display: none;
}

.recent-phone {
  list-style: none;
  margin: 0;
  padding: 0;
}

.recent-phone li {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.75rem 0;
  border-top: 1px solid var(--border);
}

.result-dot {
  width: 2.25rem;
  height: 2.25rem;
  flex-shrink: 0;
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 0.8rem;
  font-weight: 700;
}

.recent-phone .middle {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
}

.recent-phone .opp {
  font-weight: 600;
  color: var(--text);
  text-decoration: none;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.recent-phone .right {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  text-align: right;
}

.recent-phone .elo {
  font-weight: 700;
}

/* Phones, as in the phone mockup: the game list instead of the table, short labels, and At a glance values
 * on the right. */
@media (max-width: 720px) {
  .recent-phone,
  .phone-note {
    display: block;
  }

  .phone-note {
    display: inline;
  }

  .recent-wide,
  .wide-note {
    display: none;
  }

  .glance dd {
    justify-self: end;
    text-align: right;
  }

  .glance dd.reason {
    justify-self: start;
    text-align: left;
  }
}
</style>
