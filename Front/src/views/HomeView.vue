<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { getActiveLeagues, getHealth, type LeagueSummary } from '@/api/client'

// Landing page: lists the active leagues and shows whether the API and database are reachable.
const leagues = ref<LeagueSummary[]>([])
const loading = ref(true)
const apiStatus = ref<'checking' | 'ok' | 'down'>('checking')
const databaseError = ref<string | null>(null)

onMounted(async () => {
  try {
    const health = await getHealth()
    apiStatus.value = 'ok'
    databaseError.value = health.database === 'ok' ? null : health.database
    if (!databaseError.value) {
      leagues.value = await getActiveLeagues()
    }
  } catch {
    apiStatus.value = 'down'
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <section>
    <h1>Active leagues</h1>

    <p v-if="loading" class="muted">Loading…</p>
    <p v-else-if="apiStatus === 'ok' && !databaseError && leagues.length === 0" class="muted">
      No active leagues yet.
    </p>

    <ul v-if="leagues.length" class="league-list">
      <li v-for="league in leagues" :key="league.id" class="league-card">
        <h2>{{ league.name }}</h2>
        <p v-if="league.description">{{ league.description }}</p>
        <p class="muted">
          {{ league.playerCount }} players
          <template v-if="league.currentPhase">
            · {{ league.currentPhase }} ({{ league.currentPointsLimit }} pts)
          </template>
        </p>
      </li>
    </ul>

    <p class="status" :class="databaseError ? 'down' : apiStatus">
      <template v-if="apiStatus === 'checking'">Checking the API…</template>
      <template v-else-if="apiStatus === 'down'">
        API not reachable. Is LeagueApi running on port 5008?
      </template>
      <template v-else-if="databaseError">
        API connected, but the database isn't readable: {{ databaseError }}
      </template>
      <template v-else>API and database connected</template>
    </p>
  </section>
</template>

<style scoped>
.league-list {
  list-style: none;
  padding: 0;
  display: grid;
  gap: 1rem;
}

.league-card {
  background: var(--surface);
  border: 1px solid var(--border);
  border-left: 4px solid var(--primary-accent);
  border-radius: 8px;
  padding: 1rem 1.25rem;
}

.league-card h2 {
  margin: 0 0 0.25rem;
  font-size: 1.2rem;
}

.status {
  margin-top: 2rem;
  font-size: 0.9rem;
}

.status.ok {
  color: var(--success-text);
}

.status.down {
  color: var(--error-text);
}
</style>
