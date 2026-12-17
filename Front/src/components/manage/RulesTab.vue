<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import * as api from '@/api/client'
import PageSkeleton from '@/components/PageSkeleton.vue'
import RulesText from '@/components/RulesText.vue'
import { shortDate } from '@/utils/format'
import { parseRules, sectionChanges } from '@/utils/markdown'

// Manage page, Rules tab: import a Markdown file, preview it against the current rules, publish it as a new version.
const props = defineProps<{ leagueId: number }>()
const emit = defineEmits<{ notice: [text: string] }>()

const current = ref<api.RulesVersion | null>(null)
const loading = ref(true)
const error = ref('')
const draft = ref<{ fileName: string; markdown: string } | null>(null)
const notify = ref(true)
const fileError = ref('')
const publishing = ref(false)
const input = ref<HTMLInputElement | null>(null)

async function load() {
  loading.value = true
  error.value = ''
  try {
    current.value = (await api.getRules(props.leagueId)) ?? null
  } catch (e) {
    error.value = e instanceof api.ApiError && e.message ? e.message : 'Could not load the rules.'
  } finally {
    loading.value = false
  }
}
onMounted(load)

const currentBlocks = computed(() => parseRules(current.value?.markdown ?? ''))
const draftBlocks = computed(() => parseRules(draft.value?.markdown ?? ''))
const changes = computed(() => (current.value ? sectionChanges(currentBlocks.value, draftBlocks.value) : 'First version'))
const nextVersion = computed(() => (current.value?.version ?? 0) + 1)

async function pick(e: Event) {
  const file = (e.target as HTMLInputElement).files?.[0]
  fileError.value = ''
  if (!file) return
  if (!/\.(md|markdown|txt)$/i.test(file.name)) fileError.value = 'Choose a Markdown file (.md).'
  else if (file.size > api.RULES_MAX_BYTES) fileError.value = 'That file is over 200 KB.'
  else {
    const markdown = await file.text()
    if (!markdown.trim()) fileError.value = 'That file is empty.'
    else draft.value = { fileName: file.name, markdown }
  }
  if (input.value) input.value.value = ''
}

async function publish() {
  if (!draft.value) return
  publishing.value = true
  fileError.value = ''
  try {
    current.value = await api.publishRules(props.leagueId, draft.value.fileName, draft.value.markdown, notify.value)
    draft.value = null
    emit(
      'notice',
      `Rules version ${current.value.version} published.${notify.value ? ' Players got a bell notification.' : ''}`,
    )
  } catch (e) {
    fileError.value = e instanceof api.ApiError && e.message ? e.message : 'Could not publish the rules.'
  } finally {
    publishing.value = false
  }
}
</script>

<template>
  <PageSkeleton v-if="loading" layout="rows" :count="3" />
  <div v-else-if="error" class="error-banner" role="alert">
    {{ error }} <button type="button" class="link-button" @click="load">Retry</button>
  </div>

  <template v-else>
    <section class="card" aria-labelledby="import-title">
      <div class="card-head">
        <div>
          <h2 id="import-title">League rules</h2>
          <p class="muted meta">
            <template v-if="current">
              Version {{ current.version }} · published {{ shortDate(current.publishedAt) }} by
              {{ current.publishedByName }} from {{ current.fileName }}
            </template>
            <template v-else>No rules published yet.</template>
          </p>
        </div>
        <RouterLink v-if="current" :to="{ name: 'rules', params: { leagueId } }">Rules page</RouterLink>
      </div>

      <div class="import">
        <label class="btn" for="rules-file">{{ draft ? 'Choose another file' : 'Import Markdown file' }}</label>
        <input
          id="rules-file"
          ref="input"
          class="visually-hidden"
          type="file"
          accept=".md,.markdown,.txt,text/markdown"
          :disabled="publishing"
          @change="pick"
        />
        <span class="hint">.md, up to 200 KB. Headings (#, ##), bullet points and paragraphs.</span>
      </div>
      <p v-if="fileError" class="form-error" role="alert">{{ fileError }}</p>
    </section>

    <section v-if="draft" class="card draft" aria-labelledby="preview-title">
      <div class="card-head">
        <div>
          <h2 id="preview-title">Preview · not published</h2>
          <p class="muted meta">{{ draft.fileName }} · {{ changes }}</p>
        </div>
      </div>
      <RulesText :blocks="draftBlocks" />
      <div class="footer">
        <label class="check">
          <input v-model="notify" type="checkbox" :disabled="publishing" />
          Tell players in the bell
        </label>
        <span class="buttons">
          <button type="button" class="btn" :disabled="publishing" @click="draft = null">Cancel</button>
          <button type="button" class="btn btn-primary" :disabled="publishing" @click="publish">
            {{ publishing ? 'Publishing…' : `Publish as version ${nextVersion}` }}
          </button>
        </span>
      </div>
    </section>

    <section v-if="current" class="card" aria-labelledby="now-title">
      <div class="card-head">
        <h2 id="now-title">What players see now</h2>
      </div>
      <RulesText :blocks="currentBlocks" />
    </section>
  </template>
</template>

<style scoped>
.meta {
  margin: 0.2rem 0 0;
  font-size: 0.9rem;
}

.import {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem 1rem;
}

.import label.btn {
  cursor: pointer;
}

/* The file input is hidden; show its focus on the label that stands in for it. */
.import:has(input:focus-visible) label.btn {
  outline: 2px solid var(--focus-ring);
  outline-offset: 2px;
}

.draft {
  border-color: var(--border-strong);
}

.footer {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  margin-top: 1rem;
  padding-top: 0.75rem;
  border-top: 1px solid var(--border);
}

.check {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  min-height: 2.75rem;
}

.buttons {
  display: flex;
  gap: 0.5rem;
}

@media (max-width: 720px) {
  .buttons {
    width: 100%;
  }

  .buttons .btn {
    flex: 1;
  }
}
</style>
