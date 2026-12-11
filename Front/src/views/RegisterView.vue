<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import * as api from '@/api/client'
import { useAuthStore } from '@/stores/auth'
import { dayOnly, shortDate } from '@/utils/format'

// The page an invite link opens: /register?code=K7QM-3XPD-9TRW
// - new players create an account (and join the invite's league)
// - players who already have an account sign in and join (?mode=signin), or join with one click if signed in
// - a link that no longer works says why (expired, cancelled, used, not found)
const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const code = computed(() => (typeof route.query.code === 'string' ? route.query.code.trim() : ''))
const mode = computed(() => (route.query.mode === 'signin' ? 'signin' : 'signup'))

const preview = ref<api.InvitePreview | null>(null)
const loading = ref(true)
const loadError = ref('')
// Set once the player has joined: the page then shows the welcome step.
const done = ref<{
  kind: 'signup' | 'join'
  leagueName: string | null
  leagueId: number | null
} | null>(null)

async function loadPreview() {
  loadError.value = ''
  if (!code.value) {
    preview.value = null
    loading.value = false
    return
  }
  loading.value = true
  try {
    preview.value = await api.getInvitePreview(code.value)
  } catch (e) {
    loadError.value = e instanceof api.ApiError ? e.message : 'Could not reach the server.'
  } finally {
    loading.value = false
  }
}
watch(code, loadPreview, { immediate: true })
// Signing in or out changes what the page offers.
watch(
  () => auth.user?.playerId,
  () => {
    // Not while this page is signing someone up or in: it reloads the preview itself.
    if (!done.value && !submitting.value && !joining.value) void loadPreview()
  },
)

const league = computed(() => preview.value?.league ?? null)
const status = computed<api.InvitePreviewStatus>(() =>
  code.value ? (preview.value?.status ?? 'NotFound') : 'NotFound',
)
const valid = computed(() => status.value === 'Valid')
const leagueName = computed(() => league.value?.name ?? 'the league')
const startedLine = computed(() => {
  const l = league.value
  if (!l) return ''
  if (l.status === 'Draft' || !l.startDate) return 'Starting soon'
  return l.currentPhaseNumber
    ? `${dayOnly(l.startDate)} · Phase ${l.currentPhaseNumber}`
    : dayOnly(l.startDate)
})
const inviter = computed(() => preview.value?.invitedBy ?? 'the league manager')

function setMode(m: 'signup' | 'signin') {
  void router.replace({ query: { ...route.query, mode: m === 'signin' ? 'signin' : undefined } })
}

function message(e: unknown, fallback: string) {
  return e instanceof api.ApiError && e.message ? e.message : fallback
}

// ---- New account ----
const form = reactive({ displayName: '', email: '', password: '', confirmPassword: '' })
const tried = ref(false)
const submitting = ref(false)
const formError = ref('')
const serverErrors = ref<Record<string, string[]>>({})

const emailOk = (value: string) => /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(value.trim())
const clientErrors = computed(() => ({
  displayName:
    form.displayName.trim().length < 2 ? 'Enter a display name of at least 2 characters.' : '',
  email: emailOk(form.email) ? '' : 'Enter a valid email address.',
  password: form.password.length < 10 ? 'Use at least 10 characters.' : '',
  confirmPassword: !form.confirmPassword
    ? 'Type your password again.'
    : form.confirmPassword !== form.password
      ? "The passwords don't match."
      : '',
}))
function fieldError(key: keyof typeof form) {
  return (tried.value ? clientErrors.value[key] : '') || serverErrors.value[key]?.join(' ') || ''
}

async function signUp() {
  tried.value = true
  serverErrors.value = {}
  formError.value = ''
  const bad = Object.values(clientErrors.value).filter(Boolean).length
  if (bad) {
    if (bad > 1) formError.value = `Fix the ${bad} fields marked in red.`
    return
  }
  submitting.value = true
  try {
    await auth.register({
      inviteCode: code.value,
      displayName: form.displayName.trim(),
      email: form.email.trim(),
      password: form.password,
    })
    done.value = {
      kind: 'signup',
      leagueName: league.value?.name ?? null,
      leagueId: league.value?.id ?? null,
    }
  } catch (e) {
    if (e instanceof api.ApiError) {
      serverErrors.value = e.fieldErrors
      const general = [...(e.fieldErrors[''] ?? []), ...(e.fieldErrors['inviteCode'] ?? [])]
      formError.value =
        general.join(' ') || (Object.keys(e.fieldErrors).length === 0 ? e.message : '')
    } else {
      formError.value = 'Could not reach the server.'
    }
  } finally {
    submitting.value = false
  }
}

// ---- Existing account ----
const signIn = reactive({ email: '', password: '' })
const signInTried = ref(false)
const signInErrors = computed(() => ({
  email: emailOk(signIn.email) ? '' : 'Enter the email you sign in with.',
  password: signIn.password ? '' : 'Enter your password.',
}))
const joining = ref(false)
const joinError = ref('')

async function join() {
  joining.value = true
  joinError.value = ''
  try {
    const joined = await api.acceptInviteCode(code.value)
    await auth.reload()
    done.value = { kind: 'join', leagueName: joined.leagueName, leagueId: joined.leagueId }
  } catch (e) {
    if (e instanceof api.ApiError && e.type === 'already-member') {
      await loadPreview() // shows "You're already in this league"
    } else {
      joinError.value = message(e, 'Could not join the league. Try again.')
    }
  } finally {
    joining.value = false
  }
}

async function signInAndJoin() {
  signInTried.value = true
  joinError.value = ''
  if (signInErrors.value.email || signInErrors.value.password) return
  joining.value = true
  try {
    await auth.login(signIn.email.trim(), signIn.password, true)
  } catch (e) {
    joinError.value = message(e, 'Could not sign in.')
    joining.value = false
    return
  }
  const fresh = await api.getInvitePreview(code.value).catch(() => null)
  if (fresh) preview.value = fresh
  if (fresh?.status === 'Valid' && !fresh.alreadyMember && !fresh.createsAccountOnly) {
    await join()
  }
  joining.value = false
}

async function signOut() {
  await auth.logout()
}

// ---- No code, or a code we can't find ----
const typedCode = ref('')
const codeError = ref('')
function checkCode() {
  const entered = typedCode.value.trim().toUpperCase().replace(/\s+/g, '')
  if (!entered) {
    codeError.value = 'Type the code from your invite.'
    return
  }
  codeError.value = ''
  void router.replace({ query: { code: entered } })
}
watch(preview, (p) => {
  if (code.value && p?.status === 'NotFound' && typedCode.value)
    codeError.value =
      "That code isn't valid. Check it against the message you were sent, including the dashes."
})
</script>

<template>
  <div class="join-page">
    <p v-if="loading" class="muted">Loading your invite…</p>
    <div v-else-if="loadError" class="error-banner" role="alert">{{ loadError }}</div>

    <!-- Valid invite: who sent it and what you're joining, next to the form -->
    <div v-else-if="valid" class="columns">
      <section class="card invite-card" aria-labelledby="league-title">
        <div class="from">
          <span class="round-icon" aria-hidden="true">
            <svg
              width="22"
              height="22"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="1.8"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <path d="M3 7l9 6 9-6" />
              <rect x="3" y="5" width="18" height="14" rx="2" />
            </svg>
          </span>
          <div>
            <div class="kicker">You're invited</div>
            <div class="muted small">
              from <strong>{{ inviter }}</strong
              >{{ preview?.invitedByRole ? `, ${preview.invitedByRole}` : '' }}
            </div>
          </div>
        </div>
        <h1 id="league-title">
          {{ league ? `Join ${league.name}` : 'Join the Warhammer League' }}
        </h1>
        <p class="muted">
          <template v-if="auth.user && league">
            Your account, rosters and other leagues stay as they are; this just adds a new league.
          </template>
          <template v-else-if="league">
            A {{ league.gameSystem }} league. Play your games, report results here, and climb the
            Elo ladder.
          </template>
          <template v-else>Create your account to get started.</template>
        </p>
        <dl v-if="league" class="facts">
          <div>
            <dt>Players so far</dt>
            <dd>{{ league.playerCount }}</dd>
          </div>
          <div>
            <dt>Started</dt>
            <dd>{{ startedLine }}</dd>
          </div>
          <div>
            <dt>{{ auth.user ? 'Your starting Elo here' : 'Your starting Elo' }}</dt>
            <dd>{{ Math.round(league.startingElo) }}</dd>
          </div>
        </dl>
        <p class="expires muted small">
          <svg
            aria-hidden="true"
            width="16"
            height="16"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="1.8"
            stroke-linecap="round"
            stroke-linejoin="round"
          >
            <circle cx="12" cy="12" r="9" />
            <path d="M12 7v5l3 2" />
          </svg>
          This link works once and expires {{ shortDate(preview?.expiresAt) }}.
        </p>
      </section>

      <section class="card side-card" aria-labelledby="side-title">
        <!-- Welcome step -->
        <div v-if="done" class="centered" role="status">
          <span class="round-icon" aria-hidden="true">
            <svg
              width="24"
              height="24"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="1.8"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <circle cx="12" cy="12" r="9" />
              <path d="M8 12.5l2.7 2.7L16 10" />
            </svg>
          </span>
          <h2 id="side-title">
            {{
              done.kind === 'signup'
                ? `Welcome to the league, ${auth.user?.displayName ?? ''}!`
                : `You've joined ${done.leagueName}`
            }}
          </h2>
          <p class="muted">
            <template v-if="done.kind === 'signup'">
              Your account is ready and you're signed in. Start by adding your roster and uploading
              a before photo for this phase.
            </template>
            <template v-else>
              You start at {{ league ? Math.round(league.startingElo) : 1500 }} Elo here; your other
              leagues aren't affected. Add a roster for this league to get going.
            </template>
          </p>
          <div class="btn-row center">
            <RouterLink to="/leagues" class="btn btn-primary">Go to My leagues</RouterLink>
            <RouterLink
              v-if="done.leagueId"
              :to="{ name: 'players', params: { leagueId: done.leagueId } }"
              class="btn"
              >See the players</RouterLink
            >
          </div>
        </div>

        <!-- Signed in -->
        <template v-else-if="auth.user">
          <div v-if="preview?.createsAccountOnly" class="centered">
            <h2 id="side-title">This invite creates a new account</h2>
            <p class="muted">
              You're signed in as <strong>{{ auth.user.displayName }}</strong
              >. If it was meant for someone else, pass it on. To use it yourself, sign out first.
            </p>
            <button type="button" class="btn" @click="signOut">Sign out</button>
          </div>
          <template v-else-if="preview?.alreadyMember">
            <div class="centered">
              <h2 id="side-title">You're already in this league</h2>
              <p class="muted">
                {{ auth.user.displayName }} already plays in {{ leagueName }}, so this link wasn't
                used. If it was meant for someone else, pass it on to them.
              </p>
            </div>
            <div class="stack">
              <div class="who">
                <span class="initials" aria-hidden="true">{{
                  auth.user.displayName
                    .split(' ')
                    .map((w) => w[0])
                    .join('')
                    .slice(0, 2)
                }}</span>
                <div>
                  <div class="who-name">{{ auth.user.displayName }}</div>
                  <div class="muted small">{{ preview?.signedInAs?.email }}</div>
                </div>
              </div>
              <RouterLink
                v-if="league"
                :to="{ name: 'players', params: { leagueId: league.id } }"
                class="btn btn-primary wide"
                >Open {{ league.name }}</RouterLink
              >
            </div>
          </template>
          <template v-else>
            <h2 id="side-title">Join with your account</h2>
            <p class="muted small intro">You're signed in, so there's nothing to fill in.</p>
            <div class="stack">
              <div class="who">
                <span class="initials" aria-hidden="true">{{
                  auth.user.displayName
                    .split(' ')
                    .map((w) => w[0])
                    .join('')
                    .slice(0, 2)
                }}</span>
                <div>
                  <div class="who-name">{{ auth.user.displayName }}</div>
                  <div class="muted small">
                    {{ preview?.signedInAs?.email
                    }}{{
                      preview?.signedInAs?.otherLeagues.length
                        ? ` · also in ${preview.signedInAs.otherLeagues.join(', ')}`
                        : ''
                    }}
                  </div>
                </div>
              </div>
              <p v-if="joinError" class="form-error" role="alert">{{ joinError }}</p>
              <button type="button" class="btn btn-primary wide" :disabled="joining" @click="join">
                {{ joining ? 'Joining…' : `Join ${leagueName}` }}
              </button>
            </div>
            <p class="muted small foot">
              Not you, or is this link for someone else?
              <button type="button" class="link-button" @click="signOut">Sign out</button> and pass
              it on.
            </p>
          </template>
        </template>

        <!-- Signed out, existing account: sign in and join -->
        <template v-else-if="mode === 'signin' && league">
          <h2 id="side-title">Sign in to accept</h2>
          <p class="muted small intro">
            Already playing in another league? Sign in with your account and you'll be added to
            {{ leagueName }}.
          </p>
          <form class="stack" novalidate @submit.prevent="signInAndJoin">
            <div class="form-field">
              <label for="signin-email">Email</label>
              <input
                id="signin-email"
                v-model="signIn.email"
                type="email"
                autocomplete="username"
                :aria-invalid="signInTried && !!signInErrors.email"
                aria-describedby="signin-email-help"
              />
              <span
                v-if="signInTried && signInErrors.email"
                id="signin-email-help"
                class="form-error"
              >
                {{ signInErrors.email }}
              </span>
            </div>
            <div class="form-field">
              <label for="signin-password">Password</label>
              <input
                id="signin-password"
                v-model="signIn.password"
                type="password"
                autocomplete="current-password"
                :aria-invalid="signInTried && !!signInErrors.password"
                aria-describedby="signin-password-help"
              />
              <span
                v-if="signInTried && signInErrors.password"
                id="signin-password-help"
                class="form-error"
              >
                {{ signInErrors.password }}
              </span>
            </div>
            <div v-if="joinError" class="error-box" role="alert">{{ joinError }}</div>
            <button type="submit" class="btn btn-primary wide" :disabled="joining">
              {{ joining ? 'Signing in…' : 'Sign in and join' }}
            </button>
          </form>
          <p class="muted small foot center">
            New here?
            <button type="button" class="link-button" @click="setMode('signup')">
              Create an account instead
            </button>
          </p>
        </template>

        <!-- Signed out, new player: create an account -->
        <template v-else>
          <h2 id="side-title">Create your account</h2>
          <p class="muted small intro">
            You'll be signed in{{ league ? ' and added to the league' : '' }} straight away.
          </p>
          <form class="stack" novalidate @submit.prevent="signUp">
            <div class="form-field">
              <label for="displayName">Display name</label>
              <input
                id="displayName"
                v-model="form.displayName"
                type="text"
                autocomplete="nickname"
                maxlength="50"
                :aria-invalid="!!fieldError('displayName')"
                aria-describedby="displayName-help"
              />
              <span
                id="displayName-help"
                :class="fieldError('displayName') ? 'form-error' : 'hint'"
              >
                {{ fieldError('displayName') || 'Other players see this name.' }}
              </span>
            </div>
            <div class="form-field">
              <label for="email">Email</label>
              <input
                id="email"
                v-model="form.email"
                type="email"
                autocomplete="username"
                :aria-invalid="!!fieldError('email')"
                aria-describedby="email-help"
              />
              <span id="email-help" :class="fieldError('email') ? 'form-error' : 'hint'">
                {{ fieldError('email') || 'Used to sign in. Not shown to other players.' }}
              </span>
            </div>
            <div class="form-field">
              <label for="password">Password</label>
              <input
                id="password"
                v-model="form.password"
                type="password"
                autocomplete="new-password"
                :aria-invalid="!!fieldError('password')"
                aria-describedby="password-help"
              />
              <span id="password-help" :class="fieldError('password') ? 'form-error' : 'hint'">
                {{ fieldError('password') || 'At least 10 characters.' }}
              </span>
            </div>
            <div class="form-field">
              <label for="confirmPassword">Confirm password</label>
              <input
                id="confirmPassword"
                v-model="form.confirmPassword"
                type="password"
                autocomplete="new-password"
                :aria-invalid="!!fieldError('confirmPassword')"
                aria-describedby="confirm-help"
              />
              <span v-if="fieldError('confirmPassword')" id="confirm-help" class="form-error">
                {{ fieldError('confirmPassword') }}
              </span>
            </div>
            <div class="code-line muted small">
              <svg
                aria-hidden="true"
                width="16"
                height="16"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="1.8"
                stroke-linecap="round"
                stroke-linejoin="round"
              >
                <circle cx="12" cy="12" r="9" />
                <path d="M8 12.5l2.7 2.7L16 10" />
              </svg>
              <span
                >Invite code <code>{{ code.toUpperCase() }}</code> from your link</span
              >
            </div>
            <div v-if="formError" class="error-box" role="alert">{{ formError }}</div>
            <button type="submit" class="btn btn-primary wide" :disabled="submitting">
              {{ submitting ? 'Creating your account…' : 'Create account and join' }}
            </button>
          </form>
          <p class="muted small foot center">
            Already have an account?
            <button v-if="league" type="button" class="link-button" @click="setMode('signin')">
              Sign in to accept
            </button>
            <RouterLink v-else to="/login">Sign in</RouterLink>
          </p>
        </template>
      </section>
    </div>

    <!-- The link no longer works -->
    <section v-else-if="status !== 'NotFound'" class="card problem">
      <span class="round-icon" aria-hidden="true">
        <svg
          v-if="status === 'Expired'"
          width="24"
          height="24"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="1.8"
          stroke-linecap="round"
          stroke-linejoin="round"
        >
          <circle cx="12" cy="12" r="9" />
          <path d="M12 7v5l3 2" />
        </svg>
        <svg
          v-else-if="status === 'Revoked'"
          width="24"
          height="24"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="1.8"
          stroke-linecap="round"
          stroke-linejoin="round"
        >
          <circle cx="12" cy="12" r="9" />
          <path d="M8.5 8.5l7 7" />
        </svg>
        <svg
          v-else
          width="24"
          height="24"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="1.8"
          stroke-linecap="round"
          stroke-linejoin="round"
        >
          <circle cx="12" cy="8" r="4" />
          <path d="M4.5 20a7.5 7.5 0 0 1 15 0" />
        </svg>
      </span>
      <template v-if="status === 'Expired'">
        <h1>This invite link has expired</h1>
        <p class="muted">
          Invite links only last a few days. Ask <strong>{{ inviter }}</strong
          >{{ preview?.invitedByRole === 'league manager' ? ', the league manager,' : '' }} to send
          you a new one.
        </p>
      </template>
      <template v-else-if="status === 'Revoked'">
        <h1>This invite link was cancelled</h1>
        <p class="muted">
          The league manager may have sent you a newer link, so check your messages. Otherwise, ask
          <strong>{{ inviter }}</strong> for a new one.
        </p>
      </template>
      <template v-else>
        <h1>This invite has already been used</h1>
        <p class="muted">
          Each link works once. If you used it to sign up, sign in instead. If someone else used it,
          ask the league manager for a new link.
        </p>
      </template>
      <RouterLink v-if="auth.user" to="/leagues" class="btn btn-primary"
        >Go to My leagues</RouterLink
      >
      <RouterLink v-else-if="status === 'Used'" to="/login" class="btn btn-primary"
        >Sign in</RouterLink
      >
      <p v-else class="muted small">
        Already have an account? <RouterLink to="/login">Sign in</RouterLink>
      </p>
    </section>

    <!-- No code in the link, or one we can't find -->
    <section v-else class="card problem">
      <div class="centered">
        <span class="round-icon" aria-hidden="true">
          <svg
            width="24"
            height="24"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="1.8"
            stroke-linecap="round"
            stroke-linejoin="round"
          >
            <circle cx="11" cy="11" r="6.5" />
            <path d="M16 16l4.5 4.5" />
          </svg>
        </span>
        <h1>{{ code ? "We couldn't find that invite" : 'Have an invite code?' }}</h1>
        <p class="muted">
          {{
            code
              ? 'Make sure you opened the whole link. You can also type the code you were sent.'
              : 'Accounts are by invite only. Type the code from the message the league manager sent you.'
          }}
        </p>
      </div>
      <form class="stack left" novalidate @submit.prevent="checkCode">
        <div class="form-field">
          <label for="typed-code">Invite code</label>
          <input
            id="typed-code"
            v-model="typedCode"
            type="text"
            class="code-input"
            autocomplete="off"
            placeholder="e.g. K7QF-2M9X-PL4T"
            :aria-invalid="!!codeError"
            aria-describedby="typed-code-help"
          />
          <span v-if="codeError" id="typed-code-help" class="form-error" role="alert">{{
            codeError
          }}</span>
        </div>
        <button type="submit" class="btn btn-primary wide">Check code</button>
      </form>
      <p class="muted small">
        <template v-if="auth.user"
          ><RouterLink to="/leagues">Go to My leagues</RouterLink></template
        >
        <template v-else
          >Already have an account? <RouterLink to="/login">Sign in</RouterLink></template
        >
      </p>
    </section>
  </div>
</template>

<style scoped>
.join-page {
  max-width: 65rem;
  margin: 0 auto;
}

.columns {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 1.5rem;
  align-items: start;
}

.card {
  padding: 1.75rem;
}

.from {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  margin-bottom: 1.1rem;
}

.round-icon {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 2.75rem;
  height: 2.75rem;
  border-radius: 999px;
  background: var(--martian-100);
  color: var(--martian-800);
}

:root[data-theme='dark'] .round-icon {
  background: var(--martian-900);
  color: var(--martian-200);
}

.kicker {
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--primary);
}

:root[data-theme='dark'] .kicker {
  color: var(--primary-accent);
}

.small {
  font-size: 0.875rem;
}

.small strong,
.muted strong {
  color: var(--text);
  font-weight: 600;
}

h1 {
  margin: 0 0 0.4rem;
  font-size: 2rem;
  line-height: 1.2;
}

h2 {
  margin: 0 0 0.25rem;
  font-size: 1.25rem;
}

.invite-card > p {
  margin: 0 0 1.1rem;
}

.facts {
  margin: 0;
  font-size: 0.875rem;
}

.facts div {
  display: flex;
  justify-content: space-between;
  gap: 0.75rem;
  padding: 0.55rem 0;
  border-top: 1px solid var(--border);
}

.facts dt {
  color: var(--text-muted);
}

.facts dd {
  margin: 0;
  font-weight: 600;
  text-align: right;
}

.expires {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin: 0.875rem 0 0;
}

.intro {
  margin: 0 0 1.1rem;
}

.stack {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
}

.form-field .hint,
.form-field .form-error {
  font-size: 0.82rem;
}

.form-field input[aria-invalid='true'] {
  border-color: var(--error-border);
}

.code-line {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--surface-sunken);
  border: 1px solid var(--border);
}

.code-line code {
  color: var(--text);
}

.error-box,
.error-banner {
  padding: 0.6rem 0.75rem;
  border-radius: 8px;
  background: var(--error-bg);
  border: 1px solid var(--error-border);
  color: var(--error-text);
  font-size: 0.9rem;
}

.wide {
  width: 100%;
}

.foot {
  margin: 0.875rem 0 0;
}

.center {
  text-align: center;
  justify-content: center;
}

.centered {
  text-align: center;
}

.centered .round-icon {
  margin-bottom: 0.6rem;
}

.centered p {
  margin: 0 0 1.1rem;
}

.link-button {
  padding: 0;
  border: none;
  background: none;
  color: var(--link);
  font: inherit;
  text-decoration: underline;
  cursor: pointer;
}

.who {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.75rem;
  border-radius: 10px;
  background: var(--surface-sunken);
  border: 1px solid var(--border);
}

.who > div {
  min-width: 0;
  overflow-wrap: anywhere;
}

.initials {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 2.5rem;
  height: 2.5rem;
  border-radius: 999px;
  background: var(--martian-100);
  color: var(--martian-800);
  font-weight: 700;
  font-size: 0.875rem;
}

:root[data-theme='dark'] .initials {
  background: var(--martian-900);
  color: var(--martian-200);
}

.who-name {
  font-weight: 600;
}

.problem {
  max-width: 30rem;
  margin: 3.5rem auto 0;
  padding: 2rem 2rem 1.75rem;
  text-align: center;
}

.problem h1 {
  margin: 0.75rem 0 0.4rem;
  font-size: 1.6rem;
  line-height: 1.25;
}

.problem > p,
.problem .centered p {
  margin: 0 0 1.25rem;
}

.problem .small {
  margin: 1rem 0 0;
}

.left {
  text-align: left;
}

.code-input {
  text-transform: uppercase;
  letter-spacing: 0.04em;
}

@media (max-width: 760px) {
  .columns {
    grid-template-columns: minmax(0, 1fr);
    gap: 0.875rem;
  }

  .card {
    padding: 1.1rem 1rem;
  }

  h1 {
    font-size: 1.5rem;
  }

  .problem {
    margin-top: 0.5rem;
    padding: 1.5rem 1.1rem;
  }

  .problem h1 {
    font-size: 1.4rem;
  }
}
</style>
