<script setup lang="ts">
import type { RulesBlock } from '@/utils/markdown'

// A league's rules, read from Markdown by utils/markdown.ts. Used on the Rules page and the Manage page's Rules tab.
defineProps<{ blocks: RulesBlock[] }>()
</script>

<template>
  <div class="rules-text">
    <template v-for="(b, i) in blocks" :key="i">
      <h3 v-if="b.kind === 'heading'">{{ b.text }}</h3>
      <h4 v-else-if="b.kind === 'subheading'">{{ b.text }}</h4>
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
