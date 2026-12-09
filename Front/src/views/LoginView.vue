<script setup lang="ts">
import { ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { ApiError } from '@/api/client'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const email = ref('')
const password = ref('')
const rememberMe = ref(true)
const submitting = ref(false)
const error = ref<string | null>(null)

async function submit() {
  submitting.value = true
  error.value = null
  try {
    await auth.login(email.value, password.value, rememberMe.value)
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/'
    // Only follow redirects inside this site.
    await router.replace(redirect.startsWith('/') && !redirect.startsWith('//') ? redirect : '/')
  } catch (e) {
    error.value = e instanceof ApiError ? e.message : 'Could not reach the server.'
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <form class="form-card" @submit.prevent="submit">
    <h1>Sign in</h1>

    <div v-if="error" class="error-banner" role="alert">{{ error }}</div>

    <div class="field">
      <label for="email">Email</label>
      <input id="email" v-model="email" type="email" autocomplete="username" required />
    </div>

    <div class="field">
      <label for="password">Password</label>
      <input
        id="password"
        v-model="password"
        type="password"
        autocomplete="current-password"
        required
      />
    </div>

    <label class="checkbox">
      <input v-model="rememberMe" type="checkbox" />
      Keep me signed in
    </label>

    <button class="primary-button" type="submit" :disabled="submitting">
      {{ submitting ? 'Signing in…' : 'Sign in' }}
    </button>

    <p class="muted">
      Got an invite code? <RouterLink to="/register">Create your account</RouterLink>
    </p>
  </form>
</template>
