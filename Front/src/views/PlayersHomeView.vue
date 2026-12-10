<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { getMyLeagues } from '@/api/client'

// The header's "Players" link lands here and moves on to a league: the running league that started most recently,
// else one that's about to start, else the most recently finished one. The league switcher starts closed.
const router = useRouter()
const message = ref('Loading…')

onMounted(async () => {
  try {
    const mine = await getMyLeagues()
    // Most recent start first; a league that's running beats one that hasn't started yet.
    const newest = (list: typeof mine.active) =>
      [...list].sort((a, b) => (b.startDate ?? '').localeCompare(a.startDate ?? ''))[0]
    const league =
      newest(mine.active.filter((l) => l.status === 'Active')) ??
      newest(mine.active) ??
      mine.archived[0]
    if (league) {
      await router.replace({ name: 'players', params: { leagueId: league.leagueId } })
      return
    }
    message.value = "You're not in a league yet. Ask a league manager for an invite."
  } catch {
    message.value = 'Could not load your leagues.'
  }
})
</script>

<template>
  <section>
    <h1>Players</h1>
    <p class="muted" role="status">{{ message }}</p>
  </section>
</template>
