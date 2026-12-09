<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import {
  ApiError,
  createInvite,
  getInviteOptions,
  getInvites,
  revokeInvite,
  type CreatedInvite,
  type InviteOptions,
  type InviteSummary,
} from '@/api/client'

const options = ref<InviteOptions | null>(null)
const invites = ref<InviteSummary[]>([])
const loadError = ref<string | null>(null)

// New-invite form. '' = no league (admins only).
const leagueId = ref<number | ''>('')
const expiresInDays = ref(7)
const creating = ref(false)
const createError = ref<string | null>(null)
const created = ref<CreatedInvite | null>(null)
const copied = ref(false)

const inviteLink = computed(() =>
  created.value
    ? `${window.location.origin}/register?code=${encodeURIComponent(created.value.code)}`
    : '',
)

const formatDate = (iso: string | null) => (iso ? new Date(iso).toLocaleString() : '')

async function loadInvites() {
  invites.value = await getInvites()
}

onMounted(async () => {
  try {
    options.value = await getInviteOptions()
    if (!options.value.canInviteWithoutLeague && options.value.leagues.length > 0) {
      leagueId.value = options.value.leagues[0]!.id
    }
    await loadInvites()
  } catch (e) {
    loadError.value = e instanceof ApiError ? e.message : 'Could not reach the server.'
  }
})

async function create() {
  creating.value = true
  createError.value = null
  created.value = null
  copied.value = false
  try {
    created.value = await createInvite(
      leagueId.value === '' ? null : leagueId.value,
      expiresInDays.value,
    )
    await loadInvites()
  } catch (e) {
    createError.value = e instanceof ApiError ? e.message : 'Could not reach the server.'
  } finally {
    creating.value = false
  }
}

async function copyLink() {
  await navigator.clipboard.writeText(inviteLink.value)
  copied.value = true
}

async function revoke(invite: InviteSummary) {
  if (!window.confirm('Revoke this invite? Its code will stop working.')) return
  try {
    await revokeInvite(invite.id)
    await loadInvites()
  } catch (e) {
    loadError.value = e instanceof ApiError ? e.message : 'Could not reach the server.'
  }
}
</script>

<template>
  <section>
    <h1>Invites</h1>
    <div v-if="loadError" class="error-banner" role="alert">{{ loadError }}</div>

    <form v-if="options" class="new-invite" @submit.prevent="create">
      <h2>New invite</h2>

      <div class="row">
        <div class="field">
          <label for="league">League</label>
          <select id="league" v-model="leagueId">
            <option v-if="options.canInviteWithoutLeague" value="">
              No league (site access only)
            </option>
            <option v-for="league in options.leagues" :key="league.id" :value="league.id">
              {{ league.name }}{{ league.status === 'Active' ? '' : ` (${league.status})` }}
            </option>
          </select>
          <span class="field-hint">The new player joins this league automatically.</span>
        </div>

        <div class="field">
          <label for="expires">Expires after (days)</label>
          <input id="expires" v-model.number="expiresInDays" type="number" min="1" max="30" />
        </div>
      </div>

      <div v-if="createError" class="error-banner" role="alert">{{ createError }}</div>
      <button class="primary-button" type="submit" :disabled="creating">
        {{ creating ? 'Creating…' : 'Create invite' }}
      </button>

      <div v-if="created" class="created">
        <p>
          <strong>Invite created.</strong> Send this link (or the code) to the new player. It's
          shown only once, so copy it now.
        </p>
        <p class="code">{{ created.code }}</p>
        <div class="link-row">
          <input :value="inviteLink" readonly aria-label="Invite link" />
          <button class="primary-button" type="button" @click="copyLink">
            {{ copied ? 'Copied' : 'Copy link' }}
          </button>
        </div>
        <p class="muted">Expires {{ formatDate(created.expiresAt) }}. Single use.</p>
      </div>
    </form>

    <h2>Recent invites</h2>
    <p v-if="invites.length === 0" class="muted">No invites yet.</p>
    <table v-else class="invite-table">
      <thead>
        <tr>
          <th>League</th>
          <th>Created by</th>
          <th>Created</th>
          <th>Expires</th>
          <th>Status</th>
          <th>Used by</th>
          <th></th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="invite in invites" :key="invite.id">
          <td data-label="League">{{ invite.leagueName ?? '—' }}</td>
          <td data-label="Created by">{{ invite.createdBy }}</td>
          <td data-label="Created">{{ formatDate(invite.createdAt) }}</td>
          <td data-label="Expires">{{ formatDate(invite.expiresAt) }}</td>
          <td data-label="Status">
            <span class="status" :class="invite.status.toLowerCase()">{{ invite.status }}</span>
          </td>
          <td data-label="Used by" :class="{ 'no-value': !invite.usedBy }">
            {{ invite.usedBy ?? '' }}
          </td>
          <td class="actions">
            <button
              v-if="invite.status === 'Active'"
              type="button"
              class="link-button"
              @click="revoke(invite)"
            >
              Revoke
            </button>
          </td>
        </tr>
      </tbody>
    </table>
  </section>
</template>

<style scoped>
.new-invite {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: 8px;
  padding: 1rem 1.25rem 1.25rem;
  margin-bottom: 2rem;
}

.new-invite h2 {
  margin-top: 0;
  font-size: 1.15rem;
}

.row {
  display: flex;
  flex-wrap: wrap;
  gap: 1.5rem;
}

.row .field:first-child {
  flex: 1 1 280px;
}

.created {
  margin-top: 1.25rem;
  padding: 1rem;
  background: var(--info-bg);
  color: var(--info-text);
  border-left: 4px solid var(--info-border);
  border-radius: 6px;
}

.code {
  color: var(--text);
  font-family: ui-monospace, monospace;
  font-size: 1.4rem;
  letter-spacing: 0.08em;
  margin: 0.5rem 0;
}

.link-row {
  display: flex;
  gap: 0.5rem;
}

.link-row input {
  flex: 1;
  padding: 0.5rem 0.6rem;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  font: inherit;
}

.invite-table {
  width: 100%;
  background: var(--surface);
  border-collapse: collapse;
  font-size: 0.9rem;
}

.invite-table th {
  background: var(--surface-sunken);
  color: var(--text-muted);
  font-size: 0.8rem;
  text-transform: uppercase;
  letter-spacing: 0.04em;
}

.invite-table th,
.invite-table td {
  text-align: left;
  padding: 0.5rem;
  border-bottom: 1px solid var(--border);
}

/* Phones: each invite becomes a card with labelled rows. */
@media (max-width: 720px) {
  .invite-table thead {
    display: none;
  }

  .invite-table,
  .invite-table tbody,
  .invite-table tr,
  .invite-table td {
    display: block;
  }

  .invite-table {
    background: none;
  }

  .invite-table tr {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 8px;
    padding: 0.5rem 0.9rem;
    margin-bottom: 0.75rem;
  }

  .invite-table td {
    display: flex;
    justify-content: space-between;
    align-items: center;
    gap: 1rem;
    padding: 0.3rem 0;
    border-bottom: none;
    text-align: right;
  }

  .invite-table td::before {
    content: attr(data-label);
    color: var(--text-muted);
    font-size: 0.8rem;
    font-weight: 600;
    text-align: left;
  }

  /* Hide "Used by" when nobody used it, and the action row when there's nothing to do. */
  .invite-table td.no-value,
  .invite-table td.actions:not(:has(button)) {
    display: none;
  }

  .invite-table td.actions {
    justify-content: flex-end;
  }

  .invite-table td.actions .link-button {
    padding: 0.4rem 0; /* bigger tap target */
  }

  .new-invite {
    padding: 1rem;
  }

  .link-row {
    flex-wrap: wrap;
  }

  .link-row input {
    flex-basis: 100%;
    min-width: 0;
  }

  .code {
    font-size: 1.2rem;
  }
}

.status {
  border-radius: 999px;
  padding: 0.1rem 0.5rem;
  font-size: 0.8rem;
  font-weight: 600;
}

.status.active {
  background: var(--status-active-bg);
  color: var(--status-active-text);
}

.status.used {
  background: var(--status-used-bg);
  color: var(--status-used-text);
}

.status.expired {
  background: var(--status-expired-bg);
  color: var(--status-expired-text);
}
</style>
