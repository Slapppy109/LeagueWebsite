<script setup lang="ts">
import { computed } from 'vue'

// The growth league's structure at a glance: one segment per phase, finished ones filled, the current one in the
// accent colour, upcoming ones empty outlines. With `limits` each segment is labelled with its points limit (500 / 1000 …);
// without, it's a bare bar for tight spots. Screen readers get one sentence instead of the segments.
const props = defineProps<{
  /** How many phases the league has. */
  count: number
  /** The phase being played (1-based); null before the first starts. */
  current: number | null
  /** Points limit of each phase, in order. Shows labels under the segments. */
  limits?: number[]
  /** The league is over: every phase is done. */
  finished?: boolean
}>()

const steps = computed(() =>
  Array.from({ length: props.count }, (_, i) => {
    const n = i + 1
    const state = props.finished
      ? 'done'
      : props.current === null
        ? 'upcoming'
        : n < props.current
          ? 'done'
          : n === props.current
            ? 'current'
            : 'upcoming'
    return { n, state, limit: props.limits?.[i] }
  }),
)

const label = computed(() => {
  if (props.finished) return `All ${props.count} phases played`
  if (props.current === null) return `${props.count} phases, not started yet`
  const limit = props.limits?.[props.current - 1]
  return `Phase ${props.current} of ${props.count}${limit ? `, ${limit} points` : ''}`
})
</script>

<template>
  <div class="phase-steps" :class="{ labelled: !!limits }" role="img" :aria-label="label">
    <div v-for="s in steps" :key="s.n" class="step" :class="s.state">
      <span class="bar" />
      <span v-if="limits" class="limit">{{ s.limit }}</span>
    </div>
  </div>
</template>

<style scoped>
.phase-steps {
  display: flex;
  gap: 3px;
  min-width: 0;
}

.step {
  flex: 1 1 0;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
}

/* Upcoming phases are empty outlines, so they differ from played ones by shape as well as colour. */
.bar {
  display: block;
  height: 6px;
  border-radius: 3px;
  box-shadow: inset 0 0 0 1.5px var(--phase-upcoming);
}

.done .bar {
  background: var(--phase-done);
  box-shadow: none;
}

.current .bar {
  background: var(--phase-current);
  box-shadow: none;
}

.limit {
  font-family: var(--font-display);
  font-size: 0.8rem;
  font-weight: 600;
  line-height: 1;
  color: var(--text-muted);
  font-variant-numeric: tabular-nums;
}

.current .limit {
  color: var(--text);
  font-weight: 700;
}
</style>
