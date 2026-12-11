<script setup lang="ts">
import { computed, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { ApiError, resetPassword } from '@/api/client'
import { useAuthStore } from '@/stores/auth'

// Where a password reset link from the Admin page lands: /reset-password?u=<user id>&t=<token>.
// The link works once and for a day; then the player signs in with the new password.
const route = useRoute()
const router = useRouter()
const auth = useAuthStore()

const userId = typeof route.query.u === 'string' ? route.query.u : ''
const token = typeof route.query.t === 'string' ? route.query.t : ''
const linkBroken = !userId || !token

const password = ref('')
const confirm = ref('')
const showPassword = ref(false)
const tried = ref(false)
const submitting = ref(false)
const error = ref('')
const badLink = ref(false)

const passwordError = computed(() =>
  tried.value && password.value.length < 10 ? 'Use at least 10 characters.' : '',
)
const confirmError = computed(() =>
  tried.value && !passwordError.value && confirm.value !== password.value
    ? "The passwords don't match."
    : '',
)

async function submit() {
  tried.value = true
  error.value = ''
  if (passwordError.value || confirmError.value) return
  submitting.value = true
  try {
    const done = await resetPassword(userId, token, password.value)
    // Whoever was signed in on this browser isn't the one who just changed a password.
    if (auth.isSignedIn) await auth.logout()
    await router.replace({ name: 'login', query: { reset: '1', email: done.email } })
  } catch (e) {
    if (e instanceof ApiError && e.type === 'invalid-reset-link') badLink.value = true
    else if (e instanceof ApiError && e.fieldErrors.password)
      error.value = e.fieldErrors.password[0]!
    else
      error.value =
        e instanceof ApiError && e.message ? e.message : 'Could not change your password.'
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <div class="reset-page">
    <section class="card reset-card" aria-labelledby="reset-title">
      <h1 id="reset-title">Choose a new password</h1>

      <template v-if="linkBroken || badLink">
        <p class="muted">
          This reset link has expired, was already used, or isn't complete. Ask a site admin for a
          new one.
        </p>
        <RouterLink to="/login" class="btn wide">Go to sign in</RouterLink>
      </template>

      <form v-else class="stack" novalidate @submit.prevent="submit">
        <p class="muted">
          Pick something at least 10 characters long. A short sentence works well.
        </p>
        <div class="form-field">
          <label for="new-password">New password</label>
          <div class="password">
            <input
              id="new-password"
              v-model="password"
              :type="showPassword ? 'text' : 'password'"
              autocomplete="new-password"
              :aria-invalid="!!passwordError"
              aria-describedby="new-password-help"
            />
            <button
              type="button"
              class="show"
              :aria-pressed="showPassword"
              :aria-label="showPassword ? 'Hide password' : 'Show password'"
              @click="showPassword = !showPassword"
            >
              {{ showPassword ? 'Hide' : 'Show' }}
            </button>
          </div>
          <span v-if="passwordError" id="new-password-help" class="form-error">{{
            passwordError
          }}</span>
        </div>
        <div class="form-field">
          <label for="confirm-password">Type it again</label>
          <input
            id="confirm-password"
            v-model="confirm"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="new-password"
            :aria-invalid="!!confirmError"
            aria-describedby="confirm-password-help"
          />
          <span v-if="confirmError" id="confirm-password-help" class="form-error">{{
            confirmError
          }}</span>
        </div>
        <div v-if="error" class="error-box" role="alert">{{ error }}</div>
        <button type="submit" class="btn btn-primary wide" :disabled="submitting">
          {{ submitting ? 'Saving…' : 'Save new password' }}
        </button>
      </form>
    </section>
  </div>
</template>

<style scoped>
.reset-page {
  max-width: 24.5rem;
  margin: 2.5rem auto 0;
}

.reset-card {
  padding: 1.9rem 1.9rem 1.6rem;
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

h1 {
  margin: 0;
  font-size: 1.6rem;
  line-height: 1.2;
}

p {
  margin: 0;
}

.stack {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
}

.form-field .form-error {
  font-size: 0.82rem;
}

.form-field input[aria-invalid='true'] {
  border-color: var(--error-border);
}

.password {
  position: relative;
}

.password input {
  padding-right: 4rem;
}

.show {
  position: absolute;
  top: 4px;
  right: 4px;
  bottom: 4px;
  padding: 0 0.6rem;
  border: none;
  border-radius: 6px;
  background: transparent;
  color: var(--link);
  font: inherit;
  font-size: 0.82rem;
  font-weight: 600;
  cursor: pointer;
}

.error-box {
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

@media (max-width: 640px) {
  .reset-page {
    margin-top: 0.25rem;
  }

  .reset-card {
    padding: 1.4rem 1.1rem;
  }
}
</style>
