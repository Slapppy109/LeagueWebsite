<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import type { MyLeagues } from '@/api/client'
import { dateRange, dayOnly } from '@/utils/format'

// League switcher for the Players and Matches pages. Active leagues first (most recent start at the top), then
// finished leagues in grey with a flag and a "Finished" badge. Each choice links to the same page for that league.
// Site admins also see the leagues they manage without playing in them (an admin manages every league).
// The Invites page uses it too: limited to the leagues you can invite to, plus "No league" for admins.
export interface ExtraChoice {
  id: number
  name: string
  sub: string
}
const props = withDefaults(
  defineProps<{
    mine: MyLeagues
    currentId: number
    /** Shown on the button. Leave out to use the chosen league's own name and line from the list. */
    currentName?: string
    currentSub?: string
    /** The page each choice opens: Players or Matches for that league, or Invites with ?league=. */
    routeName?: 'players' | 'matches' | 'invites'
    /** Only these leagues are offered (e.g. the ones you can invite to). Leave out for all of yours. */
    allowed?: number[]
    /** One more choice under the leagues, e.g. "No league (site access only)" on Invites. */
    extra?: ExtraChoice | null
  }>(),
  { routeName: 'players', currentName: '', currentSub: '', allowed: undefined, extra: null },
)
const offered = (id: number) => !props.allowed || props.allowed.includes(id)

const route = useRoute()
const open = ref(false)
const root = ref<HTMLElement | null>(null)
const button = ref<HTMLButtonElement | null>(null)
const list = ref<HTMLElement | null>(null)

const managedRunning = computed(() =>
  (props.mine.managed ?? []).filter((l) => l.status !== 'Finished'),
)
const managedFinished = computed(() =>
  (props.mine.managed ?? []).filter((l) => l.status === 'Finished'),
)

const active = computed(() =>
  [...props.mine.active, ...managedRunning.value]
    .filter((l) => offered(l.leagueId))
    .sort((a, b) => (b.startDate ?? '').localeCompare(a.startDate ?? ''))
    .map((l) => ({
      id: l.leagueId,
      name: l.name,
      sub: l.phaseNumber
        ? `Phase ${l.phaseNumber} · ${l.pointsLimit} pts · started ${dayOnly(l.startDate)}`
        : l.status === 'Draft'
          ? 'Starting soon'
          : `Started ${dayOnly(l.startDate)}`,
    })),
)
const finished = computed(() =>
  [...props.mine.archived, ...managedFinished.value]
    .filter((l) => offered(l.leagueId))
    .sort((a, b) => (b.endDate ?? '').localeCompare(a.endDate ?? ''))
    .map((l) => ({
      id: l.leagueId,
      name: l.name,
      sub: dateRange(l.startDate, l.endDate),
    })),
)

const to = (id: number) =>
  props.routeName === 'invites'
    ? { name: 'invites', query: { league: String(id) } }
    : { name: props.routeName, params: { leagueId: id } }

// The button: the chosen league's name and line, unless the page passes its own.
const chosen = computed(() =>
  [...active.value, ...finished.value, ...(props.extra ? [props.extra] : [])].find(
    (l) => l.id === props.currentId,
  ),
)
const buttonName = computed(() => props.currentName || chosen.value?.name || '')
const buttonSub = computed(() => props.currentSub || chosen.value?.sub || '')

async function toggle() {
  open.value = !open.value
  if (open.value) {
    await nextTick()
    // Start on the selected league, or the first one.
    const target =
      list.value?.querySelector<HTMLElement>('[aria-current="page"]') ??
      list.value?.querySelector('a')
    target?.focus()
  }
}

function close(returnFocus = false) {
  if (!open.value) return
  open.value = false
  if (returnFocus) button.value?.focus()
}

// Up/Down move between leagues; Escape closes.
function onKey(event: KeyboardEvent) {
  if (event.key === 'Escape') return close(true)
  if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return
  event.preventDefault()
  const links = [...(list.value?.querySelectorAll<HTMLElement>('a') ?? [])]
  const at = links.indexOf(document.activeElement as HTMLElement)
  const next = event.key === 'ArrowDown' ? Math.min(at + 1, links.length - 1) : Math.max(at - 1, 0)
  links[next]?.focus()
}

function onDocumentClick(event: MouseEvent) {
  if (open.value && root.value && !root.value.contains(event.target as Node)) close()
}
onMounted(() => document.addEventListener('click', onDocumentClick))
onBeforeUnmount(() => document.removeEventListener('click', onDocumentClick))
watch(
  () => route.fullPath,
  () => close(),
)
</script>

<template>
  <div ref="root" class="selector" @keydown="onKey">
    <span id="league-label" class="label">League</span>
    <button
      ref="button"
      type="button"
      class="current-button"
      :class="{ open }"
      aria-haspopup="true"
      :aria-expanded="open"
      aria-controls="league-menu"
      aria-labelledby="league-label league-current"
      @click="toggle"
    >
      <span class="text">
        <span id="league-current" class="name">{{ buttonName }}</span>
        <span class="sub">{{ buttonSub }}</span>
      </span>
      <svg
        viewBox="0 0 16 16"
        width="16"
        height="16"
        aria-hidden="true"
        class="chevron"
        :class="{ open }"
      >
        <path
          d="M4 6l4 4 4-4"
          fill="none"
          stroke="currentColor"
          stroke-width="2"
          stroke-linecap="round"
          stroke-linejoin="round"
        />
      </svg>
    </button>

    <!-- Phones: the menu floats over the list with a dim backdrop; nothing below moves. -->
    <div v-if="open" class="backdrop" aria-hidden="true" @click="close()"></div>

    <div v-if="open" id="league-menu" ref="list" class="menu">
      <nav aria-label="Choose a league">
        <p class="group">Active leagues</p>
        <p v-if="!active.length" class="none">None right now</p>
        <ul>
          <li v-for="l in active" :key="l.id">
            <RouterLink
              :to="to(l.id)"
              class="option"
              :aria-current="l.id === currentId ? 'page' : undefined"
            >
              <span class="text">
                <span class="name">{{ l.name }}</span>
                <span class="sub">{{ l.sub }}</span>
              </span>
              <svg
                v-if="l.id === currentId"
                viewBox="0 0 16 16"
                width="16"
                height="16"
                aria-hidden="true"
                class="check"
              >
                <path
                  d="M3 8.5l3.2 3L13 4.5"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                />
              </svg>
            </RouterLink>
          </li>
        </ul>
        <template v-if="finished.length">
          <hr />
          <p class="group">Finished leagues</p>
          <ul>
            <li v-for="l in finished" :key="l.id">
              <RouterLink
                :to="to(l.id)"
                class="option finished"
                :aria-current="l.id === currentId ? 'page' : undefined"
              >
                <span class="text">
                  <span class="name">
                    <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true" class="flag">
                      <path
                        d="M3.5 14V2.5M3.5 3h8l-1.6 2.8L11.5 8.5h-8"
                        fill="none"
                        stroke="currentColor"
                        stroke-width="1.8"
                        stroke-linecap="round"
                        stroke-linejoin="round"
                      />
                    </svg>
                    {{ l.name }}
                  </span>
                  <span class="sub">{{ l.sub }}</span>
                </span>
                <span class="pill finished-pill">Finished</span>
                <svg
                  v-if="l.id === currentId"
                  viewBox="0 0 16 16"
                  width="16"
                  height="16"
                  aria-hidden="true"
                  class="check"
                >
                  <path
                    d="M3 8.5l3.2 3L13 4.5"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="2.2"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  />
                </svg>
              </RouterLink>
            </li>
          </ul>
        </template>
        <template v-if="extra">
          <hr />
          <ul>
            <li>
              <RouterLink
                :to="to(extra.id)"
                class="option"
                :aria-current="extra.id === currentId ? 'page' : undefined"
              >
                <span class="text">
                  <span class="name">{{ extra.name }}</span>
                  <span class="sub">{{ extra.sub }}</span>
                </span>
                <svg
                  v-if="extra.id === currentId"
                  viewBox="0 0 16 16"
                  width="16"
                  height="16"
                  aria-hidden="true"
                  class="check"
                >
                  <path
                    d="M3 8.5l3.2 3L13 4.5"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="2.2"
                    stroke-linecap="round"
                    stroke-linejoin="round"
                  />
                </svg>
              </RouterLink>
            </li>
          </ul>
        </template>
      </nav>
    </div>
  </div>
</template>

<style scoped>
.selector {
  position: relative;
  flex-shrink: 0;
}

.label {
  display: block;
  font-size: 0.75rem;
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 0.25rem;
}

.current-button {
  position: relative;
  z-index: 31;
  width: 20rem;
  max-width: 100%;
  box-sizing: border-box;
  min-height: 3rem;
  display: flex;
  align-items: center;
  gap: 0.6rem;
  padding: 0.5rem 0.75rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 10px;
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.current-button.open,
.current-button:hover {
  border-color: var(--primary-accent);
}

.text {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
}

.name {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.sub {
  font-size: 0.75rem;
  color: var(--text-muted);
}

.chevron {
  flex-shrink: 0;
  transition: transform 0.15s;
}

.chevron.open {
  transform: rotate(180deg);
}

@media (prefers-reduced-motion: reduce) {
  .chevron {
    transition: none;
  }
}

.backdrop {
  display: none;
}

.menu {
  position: absolute;
  top: calc(100% + 0.4rem);
  right: 0;
  z-index: 32;
  width: 22.5rem;
  max-height: min(28rem, 70vh);
  overflow-y: auto;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 12px;
  box-shadow: 0 14px 34px rgba(21, 13, 11, 0.25);
  padding: 0.25rem 0 0.5rem;
}

.group {
  margin: 0;
  padding: 0.6rem 0.9rem 0.25rem;
  font-size: 0.7rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.06em;
  color: var(--text-muted);
}

.none {
  margin: 0;
  padding: 0.25rem 0.9rem;
  font-size: 0.85rem;
  color: var(--text-muted);
}

ul {
  list-style: none;
  margin: 0;
  padding: 0;
}

hr {
  border: none;
  border-top: 1px solid var(--border);
  margin: 0.5rem 0 0;
}

.option {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  margin: 0 0.4rem;
  padding: 0.55rem 0.6rem;
  border-radius: 8px;
  color: var(--text);
  text-decoration: none;
}

.option:hover,
.option:focus-visible {
  background: var(--bg);
}

.option[aria-current='page'] {
  background: var(--martian-50);
}

:root[data-theme='dark'] .option[aria-current='page'] {
  background: var(--night-700);
}

/* Finished leagues: grey (still readable: 4.5:1+), with a flag and a badge. */
.option.finished .name,
.option.finished .sub {
  color: #776d67;
}

:root[data-theme='dark'] .option.finished .name,
:root[data-theme='dark'] .option.finished .sub {
  color: #958a84;
}

.finished-pill {
  background: var(--mud-100);
  color: var(--mud-700);
  font-size: 0.7rem;
}

:root[data-theme='dark'] .finished-pill {
  background: var(--night-700);
  color: var(--mud-300);
}

.flag {
  flex-shrink: 0;
}

.check {
  flex-shrink: 0;
  color: var(--primary-accent);
}

@media (max-width: 720px) {
  .selector {
    position: static;
    width: 100%;
  }

  .current-button {
    width: 100%;
  }

  .backdrop {
    display: block;
    position: fixed;
    inset: 0;
    z-index: 30;
    background: rgba(21, 13, 11, 0.45);
  }

  :root[data-theme='dark'] .backdrop {
    background: rgba(0, 0, 0, 0.6);
  }

  /* Full width, floating over the list (the page doesn't move). */
  .menu {
    left: 1rem;
    right: 1rem;
    width: auto;
    top: auto;
    margin-top: 0.4rem;
  }
}
</style>
