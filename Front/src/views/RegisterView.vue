<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { ApiError } from '@/api/client'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const form = reactive({
  // Invite links look like /register?code=K7QM-3XPD-9TRW
  inviteCode: typeof route.query.code === 'string' ? route.query.code : '',
  displayName: '',
  email: '',
  password: '',
  confirmPassword: '',
})

const submitting = ref(false)
const generalError = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})

const passwordsMatch = computed(
  () => form.confirmPassword === '' || form.password === form.confirmPassword,
)

async function submit() {
  if (form.password !== form.confirmPassword) return

  submitting.value = true
  generalError.value = null
  fieldErrors.value = {}
  try {
    await auth.register({
      inviteCode: form.inviteCode,
      displayName: form.displayName,
      email: form.email,
      password: form.password,
    })
    await router.replace('/')
  } catch (e) {
    if (e instanceof ApiError) {
      fieldErrors.value = e.fieldErrors
      const general = e.fieldErrors[''] ?? []
      generalError.value =
        general.length > 0
          ? general.join(' ')
          : Object.keys(e.fieldErrors).length === 0
            ? e.message
            : null
    } else {
      generalError.value = 'Could not reach the server.'
    }
  } finally {
    submitting.value = false
  }
}

async function signOut() {
  await auth.logout()
}
</script>

<template>
  <div v-if="auth.user" class="form-card">
    <h1>Create account</h1>
    <p>
      You're signed in as <strong>{{ auth.user.displayName }}</strong
      >. Sign out first to create a new account with this invite.
    </p>
    <button class="primary-button" type="button" @click="signOut">Sign out</button>
  </div>

  <form v-else class="form-card" @submit.prevent="submit">
    <h1>Create account</h1>
    <p class="muted">You need an invite code from the league organiser.</p>

    <div v-if="generalError" class="error-banner" role="alert">{{ generalError }}</div>

    <div class="field">
      <label for="inviteCode">Invite code</label>
      <input
        id="inviteCode"
        v-model="form.inviteCode"
        placeholder="XXXX-XXXX-XXXX"
        autocomplete="off"
        spellcheck="false"
        required
      />
      <span v-for="msg in fieldErrors.inviteCode" :key="msg" class="field-error">{{ msg }}</span>
    </div>

    <div class="field">
      <label for="displayName">Display name</label>
      <input
        id="displayName"
        v-model="form.displayName"
        autocomplete="nickname"
        minlength="2"
        maxlength="40"
        required
      />
      <span class="field-hint">Shown on leaderboards and match results.</span>
      <span v-for="msg in fieldErrors.displayName" :key="msg" class="field-error">{{ msg }}</span>
    </div>

    <div class="field">
      <label for="email">Email</label>
      <input id="email" v-model="form.email" type="email" autocomplete="username" required />
      <span class="field-hint">Used to sign in.</span>
      <span v-for="msg in fieldErrors.email" :key="msg" class="field-error">{{ msg }}</span>
    </div>

    <div class="field">
      <label for="password">Password</label>
      <input
        id="password"
        v-model="form.password"
        type="password"
        autocomplete="new-password"
        minlength="10"
        required
      />
      <span class="field-hint">At least 10 characters.</span>
      <span v-for="msg in fieldErrors.password" :key="msg" class="field-error">{{ msg }}</span>
    </div>

    <div class="field">
      <label for="confirmPassword">Confirm password</label>
      <input
        id="confirmPassword"
        v-model="form.confirmPassword"
        type="password"
        autocomplete="new-password"
        required
      />
      <span v-if="!passwordsMatch" class="field-error">The passwords don't match.</span>
    </div>

    <button class="primary-button" type="submit" :disabled="submitting || !passwordsMatch">
      {{ submitting ? 'Creating account…' : 'Create account' }}
    </button>

    <p class="muted">Already have an account? <RouterLink to="/login">Sign in</RouterLink></p>
  </form>
</template>
