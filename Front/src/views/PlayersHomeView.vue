<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useLeagueStore } from '@/stores/league'

// Three entry points land here and move straight on to a page for one of your leagues:
// - "/" (the home page, and where signing in takes you): your own player page in your latest league — the running
//   league that started most recently, else one that's about to start, else the most recently finished one. It
//   ignores the league you last looked at, so you always start on your current league.
// - The header's "Players", "Matches" and "Rules" links: that page for the selected league if you're in it (see
//   stores/league.ts), else the same latest league.
// Not in any league yet: home goes to My leagues, which explains how to join; the others say so here.
const route = useRoute()
const router = useRouter()
const section = computed(() => route.meta.section ?? 'players')
const title = computed(
  () =>
    ({ home: 'Your player page', matches: 'Matches', players: 'Players', rules: 'League rules' })[
      section.value
    ],
)
const auth = useAuthStore()
const message = ref('Loading…')
const leagueStore = useLeagueStore()

// If you click elsewhere while your leagues load (e.g. right after signing in), don't pull you back. The flag is
// set as soon as that navigation starts, while it may still be waiting on its guards.
let left = false
onBeforeRouteLeave(() => {
  left = true
})
onBeforeUnmount(() => {
  left = true
})

onMounted(async () => {
  try {
    const mine = await leagueStore.loadMine()
    if (left) return
    if (section.value === 'home') {
      // Only leagues you play in, and not the selected one: you always start on your current league.
      const played = [...mine.active, ...mine.archived].map((l) => l.leagueId)
      const latest = leagueStore.defaultLeague(played, false)
      const playerId = auth.user?.playerId
      if (latest !== null && playerId) {
        await router.replace({ name: 'player', params: { leagueId: latest, playerId } })
      } else {
        await router.replace({ name: 'leagues' })
      }
      return
    }
    const league = leagueStore.defaultLeague()
    if (league !== null) {
      await router.replace({ name: section.value, params: { leagueId: league } })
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
    <h1>{{ title }}</h1>
    <p class="muted" role="status">{{ message }}</p>
  </section>
</template>
