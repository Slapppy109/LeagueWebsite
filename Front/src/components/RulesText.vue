<script setup lang="ts">
import type { RulesBlock } from '@/utils/markdown'

// A league's rules, read from Markdown by utils/markdown.ts. Used on the Rules page and the Manage page's Rules tab.
// anchors (block index -> id) gives headings ids, for a list of sections to jump to.
defineProps<{ blocks: RulesBlock[]; anchors?: Map<number, string> }>()
</script>

<template>
  <div class="rules-text">
    <template v-for="(b, i) in blocks" :key="i">
      <h3 v-if="b.kind === 'heading'" :id="anchors?.get(i)" :tabindex="anchors ? -1 : undefined">
        {{ b.text }}
      </h3>
      <h4
        v-else-if="b.kind === 'subheading'"
        :id="anchors?.get(i)"
        :tabindex="anchors ? -1 : undefined"
      >
        {{ b.text }}
      </h4>
      <p v-else-if="b.kind === 'item'" class="item">{{ b.text }}</p>
      <p v-else>{{ b.text }}</p>
    </template>
  </div>
</template>

<style scoped>
.rules-text {
  overflow-wrap: anywhere;
}

h3 {
  margin: 1rem 0 0.25rem;
  font-family: var(--font-display);
  font-size: 1.2rem;
}

h3:first-child,
h4:first-child {
  margin-top: 0;
}

h3,
h4 {
  /* Jumping to a section stops below whatever sticks above it (see RulesView). */
  scroll-margin-top: var(--rules-sticky-offset, 1rem);
}

h3:focus,
h4:focus {
  outline: none;
}

h4 {
  margin: 0.75rem 0 0.15rem;
  font-size: 0.95rem;
}

p {
  margin: 0.4rem 0;
  font-size: 0.95rem;
}

/* A list item: a bullet in the margin. Kept as a paragraph so a list never needs grouping. */
.item {
  margin: 0.15rem 0;
  padding-left: 1.1rem;
  position: relative;
}

.item::before {
  content: '•';
  position: absolute;
  left: 0.2rem;
  color: var(--text-muted);
}
</style>
