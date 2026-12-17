<script setup lang="ts">
// Grey placeholders in the shape of the page that's loading, at about its final size, so nothing jumps when the
// data arrives. Each layout mirrors its page: the player card, tabs and chart; the standings; the current round and
// the history; a league card. It appears after a short delay, so a fast load shows no flash at all, and it only
// shimmers when the viewer hasn't asked for reduced motion. Screen readers hear "Loading…" once.
// `rows` is for a list loading inside a card or panel that's already on screen (Invites, the bell): just the rows.
withDefaults(
  defineProps<{
    layout: 'player' | 'players' | 'matches' | 'leagues' | 'admin' | 'invites' | 'rows'
    /** How many placeholder rows (`rows` layout). */
    count?: number
  }>(),
  { count: 3 },
)
</script>

<template>
  <div class="page-skeleton" :class="layout" role="status">
    <span class="visually-hidden">Loading…</span>

    <div aria-hidden="true" class="stack">
      <!-- Player page: card with name and stat tiles, the tab strip, the Elo chart card -->
      <template v-if="layout === 'player'">
        <span class="sk line crumb" />
        <div class="card">
          <div class="identity">
            <span class="sk avatar" />
            <div class="names">
              <span class="sk line name" />
              <span class="sk line army" />
              <span class="sk line pill" />
            </div>
          </div>
          <div class="tiles five">
            <span v-for="i in 5" :key="i" class="sk tile" />
          </div>
        </div>
        <div class="tabs">
          <span v-for="i in 4" :key="i" class="sk line tab" />
        </div>
        <div class="card">
          <span class="sk line heading" />
          <span class="sk chart" />
        </div>
      </template>

      <!-- Players: the standings card -->
      <div v-else-if="layout === 'players'" class="card">
        <span class="sk line heading" />
        <div v-for="i in 6" :key="i" class="row">
          <span class="sk line pos" />
          <span class="sk dot" />
          <span class="sk line who" />
          <span class="sk line num" />
        </div>
      </div>

      <!-- Matches: the current round, then the history -->
      <template v-else-if="layout === 'matches'">
        <div class="card">
          <span class="sk line kicker" />
          <span class="sk line heading" />
          <div v-for="i in 3" :key="i" class="game">
            <span class="side"><span class="sk line who" /><span class="sk line army" /></span>
            <span class="sk line num" />
            <span class="side right"
              ><span class="sk line who" /><span class="sk line army"
            /></span>
          </div>
        </div>
        <div class="card">
          <span class="sk line heading" />
          <span v-for="i in 3" :key="i" class="sk line round" />
        </div>
      </template>

      <!-- Admin: the Leagues / Players switch, then the table card -->
      <template v-else-if="layout === 'admin'">
        <span class="sk switch" />
        <div class="card">
          <div class="head">
            <span class="sk line heading" />
            <span class="sk button" />
          </div>
          <div v-for="i in 5" :key="i" class="row">
            <span class="sk line who" />
            <span class="sk line pill-sm" />
            <span class="sk line num" />
          </div>
        </div>
      </template>

      <!-- Invites: the invite form, the three counts, then the list -->
      <template v-else-if="layout === 'invites'">
        <div class="card">
          <span class="sk line heading" />
          <span class="sk switch" />
          <div class="form-row">
            <span class="sk field" />
            <span class="sk button" />
          </div>
        </div>
        <div class="tiles three">
          <span v-for="i in 3" :key="i" class="sk tile short" />
        </div>
        <div class="card">
          <span class="sk line heading" />
          <div v-for="i in 3" :key="i" class="list-row">
            <span class="sk line who" />
            <span class="sk line pill-sm" />
          </div>
        </div>
      </template>

      <!-- A list inside a card or panel: rows of a title and a detail line -->
      <div v-else-if="layout === 'rows'" class="rows">
        <div v-for="i in count" :key="i" class="list-row">
          <span class="sk line pill-sm" />
          <span class="sk line who" />
          <span class="sk line army" />
        </div>
      </div>

      <!-- My leagues: a league card and the archived bar -->
      <template v-else>
        <span class="sk line section" />
        <div class="card league">
          <span class="sk line name" />
          <span class="sk line army" />
          <div class="tiles four">
            <span v-for="i in 4" :key="i" class="sk tile" />
          </div>
          <span class="sk next" />
          <span class="sk button" />
        </div>
        <div class="card bar"><span class="sk line heading" /></div>
      </template>
    </div>
  </div>
</template>

<style scoped>
/* Hidden for the first 150ms: most loads on the home server finish before it shows. */
.page-skeleton {
  animation: appear 0s linear 150ms both;
}

@keyframes appear {
  from {
    visibility: hidden;
  }
  to {
    visibility: visible;
  }
}

.stack {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 12px;
  padding: 1rem 1.25rem;
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}

/* ---- Placeholder blocks ---- */
.sk {
  display: block;
  border-radius: 6px;
  background: var(--skeleton);
}

@media (prefers-reduced-motion: no-preference) {
  .sk {
    background: linear-gradient(
        90deg,
        var(--skeleton) 0%,
        var(--skeleton-shine) 50%,
        var(--skeleton) 100%
      )
      0 0 / 200% 100%;
    animation: shimmer 1.4s ease-in-out infinite;
  }
}

@keyframes shimmer {
  from {
    background-position: 100% 0;
  }
  to {
    background-position: -100% 0;
  }
}

.line {
  height: 0.9rem;
}

.crumb {
  width: 14rem;
  max-width: 60%;
}
.heading {
  width: 9rem;
  height: 1.25rem;
}
.kicker {
  width: 6rem;
  height: 0.7rem;
}
.section {
  width: 10rem;
  height: 1.35rem;
}
.name {
  width: 12rem;
  max-width: 80%;
  height: 1.6rem;
}
.army {
  width: 16rem;
  max-width: 90%;
}

/* Player card */
.identity {
  display: flex;
  align-items: center;
  gap: 0.875rem;
}
.names {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
  min-width: 0;
}
.avatar {
  width: 3.5rem;
  height: 3.5rem;
  border-radius: 50%;
  flex-shrink: 0;
}
.tiles {
  display: grid;
  gap: 0.5rem;
}
.tiles.five {
  grid-template-columns: repeat(5, minmax(0, 1fr));
}
.tiles.four {
  grid-template-columns: repeat(4, minmax(0, 1fr));
}
.tile {
  height: 5rem;
  border-radius: 10px;
}
.tabs {
  display: flex;
  gap: 1.5rem;
  padding: 0.75rem 0.9rem;
  border-bottom: 1px solid var(--border);
}
.tab {
  width: 4.5rem;
}
.chart {
  height: 15rem;
  border-radius: 8px;
}

/* Standings rows and games */
.row,
.game {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.55rem 0;
  border-top: 1px solid var(--border);
}
.pos {
  width: 1.2rem;
}
.dot {
  width: 1.75rem;
  height: 1.75rem;
  border-radius: 50%;
}
.who {
  flex: 1;
  max-width: 14rem;
}
.num {
  width: 3rem;
  margin-left: auto;
}
.game .num {
  flex: none;
  margin: 0;
  width: 2rem;
}
.pill {
  width: 7rem;
  height: 1.1rem;
  border-radius: 999px;
}
/* A game: both players with their army line, as two short lines each side */
.game {
  padding: 1.1rem 0;
}
.side {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  min-width: 0;
}
.side.right {
  align-items: flex-end;
}
.side .who {
  width: 9rem;
  max-width: 100%;
  flex: none;
}
.side .army {
  width: 14rem;
  max-width: 100%;
  height: 0.75rem;
}
.pill-sm {
  width: 4.5rem;
  height: 1rem;
  border-radius: 999px;
}
/* Admin */
.switch {
  width: 16rem;
  height: 2.75rem;
  border-radius: 10px;
}
.head {
  display: flex;
  align-items: center;
  justify-content: space-between;
}
/* Rows inside an existing card or panel */
.rows {
  display: flex;
  flex-direction: column;
}
.list-row {
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
  padding: 0.75rem 0;
  border-top: 1px solid var(--border);
}
.list-row:first-child {
  border-top: none;
}
.list-row .who {
  width: 12rem;
  max-width: 70%;
  flex: none;
}
.list-row .army {
  height: 0.75rem;
}
.tiles.three {
  grid-template-columns: repeat(3, minmax(0, 1fr));
}
.tile.short {
  height: 4.25rem;
}
.form-row {
  display: flex;
  gap: 0.75rem;
  align-items: center;
}
.field {
  flex: 1;
  height: 2.75rem;
  border-radius: 8px;
}
.round {
  height: 2.75rem;
  border-radius: 8px;
}

/* League card */
.league {
  max-width: 30rem;
}
.next {
  height: 3.5rem;
  border-radius: 8px;
}
.button {
  width: 9rem;
  height: 2.75rem;
  border-radius: 8px;
}
.bar {
  padding: 1.1rem 1.25rem;
}

@media (max-width: 900px) {
  .tiles.five {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

/* Phones: the player card's compact one-row tiles and the segmented tabs, as on the real page */
@media (max-width: 560px) {
  .card {
    padding: 0.875rem;
  }
  .avatar {
    width: 2.5rem;
    height: 2.5rem;
  }
  .tiles.five,
  .tiles.four {
    grid-template-columns: repeat(4, minmax(0, 1fr));
    gap: 0.375rem;
  }
  .tiles.five .tile:nth-child(5) {
    display: none;
  }
  .tile {
    height: 3.25rem;
  }
  .tabs {
    gap: 0.5rem;
    border: none;
    border-radius: 12px;
    padding: 0.85rem;
    background: var(--surface-sunken);
  }
  .tab {
    flex: 1;
    visibility: hidden; /* the strip alone is the placeholder; bars inside it would match its colour */
  }
  .chart {
    height: 11rem;
  }
  .switch {
    width: 100%;
  }
  .form-row {
    flex-direction: column;
    align-items: stretch;
  }
  .form-row .button {
    width: 100%;
  }
}
</style>
