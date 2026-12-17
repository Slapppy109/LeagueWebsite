<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import * as api from '@/api/client'
import LeagueSelector from '@/components/LeagueSelector.vue'
import PageSkeleton from '@/components/PageSkeleton.vue'
import RulesText from '@/components/RulesText.vue'
import { leagueSubLine, shortDate } from '@/utils/format'
import { parseRules } from '@/utils/markdown'

// A league's rules as its manager last published them (Manage page, Rules tab). Read-only, for every member.
const route = useRoute()
const leagueId = computed(() => Number(route.params.leagueId))

const league = ref<api.LeagueDetail | null>(null)
const rules = ref<api.RulesVersion | null>(null)
const mine = ref<api.MyLeagues>({ active: [], archived: [], managed: [] })
const loading = ref(true)
const error = ref('')

watch(
  leagueId,
  async (id) => {
    loading.value = true
    error.value = ''
    try {
      const [lg, r, my] = await Promise.all([api.getLeague(id), api.getRules(id), api.getMyLeagues()])
      league.value = lg
      rules.value = r ?? null
      mine.value = my
    } catch (e) {
      error.value = e instanceof api.ApiError && e.status === 404 ? 'League not found.' : 'Could not load the rules.'
    } finally {
      loading.value = false
    }
  },
  { immediate: true },
)

const blocks = computed(() => parseRules(rules.value?.markdown ?? ''))
</script>

<template>
  <div class="rules-page">
    <div class="top">
      <div class="title">
        <h1>League rules</h1>
        <p v-if="rules && !loading" class="muted">
          Version {{ rules.version }} · updated {{ shortDate(rules.publishedAt) }} by {{ rules.publishedByName }}
        </p>
      </div>
      <LeagueSelector
        v-if="league"
        :mine="mine"
        :current-id="league.id"
        :current-name="league.name"
        :current-sub="leagueSubLine(league)"
        route-name="rules"
      />
    </div>

    <PageSkeleton v-if="loading" layout="rows" :count="4" />
    <div v-else-if="error" class="error-banner" role="alert">{{ error }}</div>
    <p v-else-if="!rules" class="card muted">Your league manager hasn't published any rules yet.</p>
    <section v-else class="card">
      <RulesText :blocks="blocks" />
    </section>
  </div>
</template>

<style scoped>
.rules-page {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

h1 {
  margin: 0;
  font-size: var(--page-title-size);
  line-height: 1.2;
}

.title p {
  margin: 0.25rem 0 0;
}

.top {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 1rem 1.5rem;
}

.card {
  max-width: 48rem;
}

@media (max-width: 720px) {
  h1 {
    font-size: var(--page-title-size-phone);
  }

  .top {
    flex-direction: column;
    align-items: stretch;
    gap: 0.875rem;
  }
}
</style>
