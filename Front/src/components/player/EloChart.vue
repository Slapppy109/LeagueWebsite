<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import type { EloHistory, MatchRow } from '@/api/client'
import { elo, eloChange, shortDate } from '@/utils/format'
import { resultText } from './results'

// Elo after each confirmed game. X axis = game number, one band per phase (the active one shaded).
// Hover, tap or tab to a point for its details.
const props = defineProps<{
  history: EloHistory
  startDate: string | null
  activePhaseId: number | null
  matchesById: Map<number, MatchRow>
}>()

// The SVG is drawn at the chart's real pixel width, so text stays readable on phones instead of shrinking.
const root = ref<HTMLElement | null>(null)
const width = ref(1000)
let observer: ResizeObserver | null = null
onMounted(() => {
  if (!root.value) return
  width.value = root.value.clientWidth || 1000
  observer = new ResizeObserver((entries) => {
    width.value = Math.max(Math.round(entries[0]!.contentRect.width), 280)
  })
  observer.observe(root.value)
})
onBeforeUnmount(() => observer?.disconnect())

const narrow = computed(() => width.value < 600)
const W = computed(() => width.value)
const H = computed(() => (narrow.value ? 210 : 240))
const LEFT = computed(() => (narrow.value ? 44 : 64))
const RIGHT = computed(() => W.value - (narrow.value ? 12 : 30))
const TOP = 26
const BOTTOM = computed(() => H.value - 68)

const points = computed(() => props.history.points)
const count = computed(() => Math.max(points.value.length - 1, 1))
const x = (i: number) => LEFT.value + ((RIGHT.value - LEFT.value) * i) / count.value
const slot = computed(() => (RIGHT.value - LEFT.value) / count.value)

const scale = computed(() => {
  const values = points.value.map((p) => p.elo)
  const min = Math.min(...values)
  const max = Math.max(...values)
  const span = Math.max(max - min, 10)
  const step = [5, 10, 20, 25, 50, 100, 200].find((s) => span / s <= 4) ?? 500
  const lo = Math.floor((min - span * 0.08) / step) * step
  const hi = Math.ceil((max + span * 0.08) / step) * step
  const ticks: number[] = []
  for (let v = lo; v <= hi + 1e-9; v += step) ticks.push(v)
  return { lo, hi, ticks }
})
const y = (value: number) =>
  BOTTOM.value -
  ((BOTTOM.value - TOP) * (value - scale.value.lo)) / (scale.value.hi - scale.value.lo || 1)

const line = computed(() =>
  points.value.map((p) => `${x(p.index).toFixed(1)},${y(p.elo).toFixed(1)}`).join(' '),
)

// Phase bands start at the point before the phase's first game.
const bands = computed(() =>
  props.history.phases.map((band) => {
    const from = x(Math.max(band.firstIndex - 1, 0))
    const to = x(band.lastIndex)
    return { ...band, from, to, active: band.phaseId === props.activePhaseId }
  }),
)

// Label every game, or every n-th one once there are many.
const xTicks = computed(() => {
  const fit = Math.max(Math.floor((RIGHT.value - LEFT.value) / 28), 2)
  const every = Math.ceil(points.value.length / fit)
  return points.value.filter((p) => p.index % every === 0 || p.index === points.value.length - 1)
})

const peak = computed(() => Math.max(...points.value.map((p) => p.elo)))
const current = computed(() => points.value[points.value.length - 1]!)
const summary = computed(
  () =>
    `Elo after each game. Started at ${elo(props.history.startingElo)}, peaked at ${elo(peak.value)}, now ${elo(current.value.elo)}.`,
)

const hover = ref<number | null>(null)
const tip = computed(() => {
  if (hover.value === null) return null
  const p = points.value[hover.value]!
  const left = (x(p.index) / W.value) * 100
  const top = (y(p.elo) / H.value) * 100
  if (p.index === 0) {
    return {
      left,
      top,
      heading: `Start · ${shortDate(props.startDate)}`,
      detail: 'Starting rating',
      value: `Elo ${elo(p.elo)}`,
    }
  }
  const row = p.matchId ? props.matchesById.get(p.matchId) : undefined
  const score = row ? ` ${row.myVp}–${row.opponentVp}` : ''
  const change = p.noShow ? 'no change, no-show' : eloChange(p.delta)
  return {
    left,
    top,
    heading: `Game ${p.index} · ${shortDate(p.date)}`,
    detail: `vs ${p.opponentName} · ${resultText(p.result, p.noShow)}${score}`,
    value: `Elo ${elo(p.elo)} (${change})`,
  }
})

/** Hover / tap area around each point, kept inside the chart. */
function hitStyle(i: number) {
  const from = Math.max(x(i) - slot.value / 2, 0)
  const to = Math.min(x(i) + slot.value / 2, W.value)
  return {
    left: `${(from / W.value) * 100}%`,
    width: `${((to - from) / W.value) * 100}%`,
    height: `${(BOTTOM.value / H.value) * 100}%`,
  }
}

function aria(i: number) {
  const p = points.value[i]!
  if (i === 0) return `Start of league. Elo ${elo(p.elo)}`
  return `Game ${i}, ${shortDate(p.date)} vs ${p.opponentName}, ${resultText(p.result, p.noShow)}. Elo ${elo(p.elo)}`
}
</script>

<template>
  <div ref="root" class="chart" role="group" :aria-label="summary" @mouseleave="hover = null">
    <svg :viewBox="`0 0 ${W} ${H}`" :width="W" :height="H" aria-hidden="true">
      <template v-for="band in bands" :key="band.phaseId">
        <rect
          v-if="band.active"
          :x="band.from"
          :y="TOP"
          :width="Math.max(band.to - band.from, 0)"
          :height="BOTTOM - TOP"
          class="band"
        />
        <line
          v-if="band.firstIndex > 1"
          :x1="band.from"
          :y1="TOP"
          :x2="band.from"
          :y2="BOTTOM"
          class="divider"
        />
        <text :x="band.from + 4" y="18" class="label">{{ band.name }} · K {{ band.kFactor }}</text>
      </template>

      <template v-for="tick in scale.ticks" :key="tick">
        <line :x1="LEFT" :y1="y(tick)" :x2="RIGHT" :y2="y(tick)" class="grid" />
        <text :x="LEFT - 10" :y="y(tick) + 4" class="label" text-anchor="end">{{ tick }}</text>
      </template>

      <line :x1="LEFT" :y1="BOTTOM" :x2="RIGHT" :y2="BOTTOM" class="axis" />
      <template v-for="p in xTicks" :key="p.index">
        <line :x1="x(p.index)" :y1="BOTTOM" :x2="x(p.index)" :y2="BOTTOM + 5" class="axis" />
        <text :x="x(p.index)" :y="BOTTOM + 20" class="label tick" text-anchor="middle">
          {{ p.index }}
        </text>
      </template>
      <text :x="(LEFT + RIGHT) / 2" :y="H - 12" class="label axis-title" text-anchor="middle">
        Game
      </text>

      <line v-if="tip" :x1="x(hover!)" :y1="TOP" :x2="x(hover!)" :y2="BOTTOM" class="guide" />
      <polyline :points="line" class="line" />
      <circle
        v-for="p in points"
        :key="p.index"
        :cx="x(p.index)"
        :cy="y(p.elo)"
        :r="p.index === points.length - 1 || p.index === hover ? 6 : 3.5"
        :class="p.index === points.length - 1 || p.index === hover ? 'dot-current' : 'dot'"
      />
    </svg>

    <button
      v-for="p in points"
      :key="p.index"
      type="button"
      class="hit"
      :style="hitStyle(p.index)"
      :aria-label="aria(p.index)"
      @mouseenter="hover = p.index"
      @focus="hover = p.index"
      @click="hover = p.index"
      @blur="hover = null"
    ></button>

    <div
      v-if="tip"
      class="tip"
      role="status"
      :class="{ below: tip.top < 42, right: tip.left > 80, left: tip.left < 18 }"
      :style="{ left: `${tip.left}%`, top: `${tip.top}%` }"
    >
      <div class="tip-heading">{{ tip.heading }}</div>
      <div>{{ tip.detail }}</div>
      <div class="tip-value">{{ tip.value }}</div>
    </div>
  </div>
</template>

<style scoped>
.chart {
  position: relative;
  width: 100%;
}

svg {
  display: block;
  width: 100%;
  overflow: visible;
}

.band {
  fill: var(--martian-50);
}

:root[data-theme='dark'] .band {
  fill: var(--night-700);
}

.grid {
  stroke: var(--mud-100);
}

:root[data-theme='dark'] .grid {
  stroke: var(--night-600);
}

.axis {
  stroke: var(--mud-400);
}

.divider {
  stroke: var(--mud-400);
  stroke-dasharray: 4 4;
}

.guide {
  stroke: var(--mud-400);
}

.label {
  font-size: 12px;
  fill: var(--text-muted);
}

.tick {
  font-size: 13px;
}

.axis-title {
  font-size: 13px;
  font-weight: 600;
}

.line {
  fill: none;
  stroke: var(--primary-accent);
  stroke-width: 3;
  stroke-linejoin: round;
  stroke-linecap: round;
}

.dot {
  fill: var(--primary-accent);
}

.dot-current {
  fill: var(--surface);
  stroke: var(--primary-accent);
  stroke-width: 3;
}

.hit {
  position: absolute;
  top: 0;
  padding: 0;
  border: none;
  background: transparent;
  cursor: crosshair;
}

.tip {
  position: absolute;
  z-index: 2;
  transform: translate(-50%, calc(-100% - 16px));
  pointer-events: none;
  background: var(--asphalt-500);
  color: #ffffff;
  border-radius: 8px;
  padding: 0.5rem 0.7rem;
  font-size: 0.8rem;
  line-height: 1.4;
  white-space: nowrap;
  box-shadow: 0 6px 18px rgba(21, 13, 11, 0.3);
}

:root[data-theme='dark'] .tip {
  background: var(--mud-50);
  color: var(--asphalt-500);
}

.tip.below {
  transform: translate(-50%, 16px);
}

.tip.right {
  transform: translate(-88%, calc(-100% - 16px));
}

.tip.right.below {
  transform: translate(-88%, 16px);
}

.tip.left {
  transform: translate(-12%, calc(-100% - 16px));
}

.tip.left.below {
  transform: translate(-12%, 16px);
}

.tip-heading {
  font-weight: 700;
}

.tip-value {
  color: var(--martian-300);
  font-weight: 600;
}

:root[data-theme='dark'] .tip-value {
  color: var(--rust-700);
}
</style>
