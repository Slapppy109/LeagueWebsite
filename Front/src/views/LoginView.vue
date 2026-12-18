<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError, errorMessage } from '@/api/client'
import { useAuthStore } from '@/stores/auth'

// Sign in. There's no way to register here: accounts are invite-only, made from an invite link (/register?code=…).
const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const email = ref(typeof route.query.email === 'string' ? route.query.email : '') // prefilled after a password reset
const password = ref('')
const rememberMe = ref(true)
const showPassword = ref(false)
const tried = ref(false)
const submitting = ref(false)
const error = ref('')
// After 5 wrong passwords the API locks the account for 15 minutes; the button stays off until the email changes.
const lockedEmail = ref('')
const locked = computed(
  () => !!lockedEmail.value && lockedEmail.value === email.value.trim().toLowerCase(),
)
// After a lock-out, typing a different email clears the lock-out message (it was about the other account).
watch(email, () => {
  if (!locked.value && lockedEmail.value) error.value = ''
})

const banner = computed(() =>
  route.query.signedOut
    ? "You've signed out."
    : route.query.reset
      ? 'Your password is changed. Sign in with the new one.'
      : typeof route.query.redirect === 'string'
        ? "Sign in to see that page. You'll go straight back to it."
        : '',
)

const emailError = computed(() =>
  tried.value && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email.value.trim())
    ? 'Enter the email you sign in with.'
    : '',
)
const passwordError = computed(() => (tried.value && !password.value ? 'Enter your password.' : ''))

async function submit() {
  tried.value = true
  if (emailError.value || passwordError.value || locked.value) return
  submitting.value = true
  error.value = ''
  try {
    await auth.login(email.value.trim(), password.value, rememberMe.value)
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/'
    // Only follow redirects inside this site.
    await router.replace(redirect.startsWith('/') && !redirect.startsWith('//') ? redirect : '/')
  } catch (e) {
    error.value = errorMessage(e, 'Could not reach the server.')
    if (e instanceof ApiError && e.type === 'locked-out')
      lockedEmail.value = email.value.trim().toLowerCase()
    password.value = ''
    tried.value = false // the message above says what's wrong; don't also flag the emptied password
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <div class="signin-page">
    <div v-if="banner" class="status-box" role="status">{{ banner }}</div>

    <section class="card signin-card" aria-labelledby="signin-title">
      <h1 id="signin-title">Sign in</h1>
      <form class="stack" novalidate @submit.prevent="submit">
        <div class="form-field">
          <label for="email">Email</label>
          <input
            id="email"
            v-model="email"
            type="email"
            autocomplete="username"
            :aria-invalid="!!emailError"
            aria-describedby="email-help"
          />
          <span v-if="emailError" id="email-help" class="form-error">{{ emailError }}</span>
        </div>

        <div class="form-field">
          <label for="password">Password</label>
          <div class="password">
            <input
              id="password"
              v-model="password"
              :type="showPassword ? 'text' : 'password'"
              autocomplete="current-password"
              :aria-invalid="!!passwordError"
              aria-describedby="password-help"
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
          <span v-if="passwordError" id="password-help" class="form-error">{{
            passwordError
          }}</span>
        </div>

        <label class="remember">
          <input v-model="rememberMe" type="checkbox" />
          Keep me signed in on this device
        </label>

        <div v-if="error" class="error-box" role="alert">{{ error }}</div>

        <button type="submit" class="btn btn-primary wide" :disabled="submitting || locked">
          {{ submitting ? 'Signing in…' : 'Sign in' }}
        </button>
      </form>
      <p class="forgot muted">Forgot your password? Ask a site admin to send you a reset link.</p>
    </section>
  </div>
</template>

<style scoped>
.signin-page {
  max-width: 24.5rem;
  margin: 2.5rem auto 0;
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.signin-card {
  padding: 1.9rem 1.9rem 1.6rem;
}

h1 {
  margin: 0 0 1.1rem;
  font-size: 2.1rem;
  line-height: 1.2;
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

.remember {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  min-height: 2.25rem;
  font-size: 0.9rem;
  cursor: pointer;
}

.remember input {
  width: 1.1rem;
  height: 1.1rem;
  margin: 0;
  accent-color: var(--primary);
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

.forgot {
  margin: 1rem 0 0;
  font-size: 0.82rem;
  text-align: center;
}

@media (max-width: 640px) {
  .signin-page {
    margin-top: 0.25rem;
  }

  .signin-card {
    padding: 1.4rem 1.1rem;
  }

  h1 {
    font-size: var(--page-title-size-phone);
  }
}
</style>
