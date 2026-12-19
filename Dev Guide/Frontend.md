# Frontend guide (`Front/`)

← [Dev Guide home](README.md) · [Backend](Backend.md) · [Database](Database.md)

The site is a Vue 3 single-page app written in TypeScript, built with Vite, with Pinia for shared state and Vue
Router for pages. It has no UI library: every component and style is our own. Detailed per-page notes:
[Front/README.md](../Front/README.md). The look: [Front/DESIGN.md](../Front/DESIGN.md).

## Contents
1. [Tooling](#tooling)
2. [Folder tour](#folder-tour)
3. [How the app starts](#how-the-app-starts)
4. [Pages](#pages)
5. [Shared state: Pinia stores](#shared-state-pinia-stores)
6. [Talking to the API](#talking-to-the-api)
7. [Components, composables and utils](#components-composables-and-utils)
8. [Patterns you'll see everywhere](#patterns-youll-see-everywhere)
9. [Styling](#styling)
10. [Vue rules](#vue-rules)
11. [Recipes](#recipes)
12. [Gotchas](#gotchas)

---

## Tooling

| Command (in `Front`) | What |
|---|---|
| `npm install` | install packages (once, and after `package.json` changes) |
| `npm run dev` | dev server on http://localhost:5173 with hot reload; `/api` goes to the API on :5008 |
| `npm run type-check` | `vue-tsc`: TypeScript across `.ts` and `.vue` files |
| `npm run lint` | oxlint, then ESLint (both auto-fix what they can) |
| `npm run format` | Prettier over `src/` |
| `npm run build` | type-check + production build into `Front/dist` |
| `node scripts/check-contrast.mjs` | checks every colour token pair passes contrast (text 4.5:1, UI parts 3:1) in both themes |

Config files: [package.json](../Front/package.json) (versions: Vue 3.5, Pinia, Vue Router, Vite, TypeScript 6),
[vite.config.ts](../Front/vite.config.ts) (the `/api` proxy and the `@` → `src` alias), `eslint.config.ts`,
`.oxlintrc.json`, `.prettierrc.json`, `tsconfig.*.json`.

Editor: VS Code with **Vue (Official)**. Browser: the Vue devtools extension shows stores and components live.

## Folder tour

```
Front/
├─ index.html              sets the theme before Vue loads (no flash of the wrong theme)
├─ DESIGN.md               the design direction: read before UI work
├─ scripts/check-contrast.mjs
└─ src/
   ├─ main.ts              creates the app: global CSS, Pinia, router
   ├─ App.vue              the shell: header, nav, phone menu, theme switch, bell, <RouterView>
   ├─ router/index.ts      every route + the sign-in guard
   ├─ api/client.ts        EVERY call to the API, and the TypeScript types of its responses
   ├─ stores/              Pinia stores: auth, league, notifications, theme
   ├─ views/               one component per page (route)
   ├─ components/          shared pieces + one folder per feature (player/, manage/, matches/, admin/)
   ├─ composables/         reusable logic hooks (useDismiss)
   ├─ utils/               plain functions: formatting, Markdown reading
   └─ assets/              palette.css (colour tokens), league.css (shared styles), fonts/
```

## How the app starts

1. [src/main.ts](../Front/src/main.ts) loads the global CSS, installs Pinia and the router, and mounts
   [App.vue](../Front/src/App.vue).
2. Before every page, the router guard in [router/index.ts](../Front/src/router/index.ts) (`router.beforeEach`)
   waits for `useAuthStore().load()` (one `GET /api/auth/me` per page load) and then:
   - public pages (`meta.public`: login, register, reset password) open for anyone;
   - everything else needs a signed-in user, otherwise → `/login?redirect=…`;
   - `meta.adminOnly` pages (Admin) send non-admins home.
3. `router.afterEach` *selects* the league in the address (any `/leagues/:leagueId/...` page), so the header links
   and league switchers follow you around (see [league store](#shared-state-pinia-stores)).
4. App.vue draws the header. Its nav links come from `auth` (Invites and Manage only for managers, Admin only for
   admins). Below 720 px they move into a ☰ menu.

## Pages

Each route maps to one file in [src/views/](../Front/src/views). The route list (with comments) is in
[router/index.ts](../Front/src/router/index.ts).

| URL | View | What it does / main API calls |
|---|---|---|
| `/` | [PlayersHomeView.vue](../Front/src/views/PlayersHomeView.vue) | Redirects to your own Player page in your latest league. The same view handles the header's `/players`, `/matches` and `/rules` links, which open the selected league. |
| `/leagues` | [HomeView.vue](../Front/src/views/HomeView.vue) | My leagues: invite banners, a card per active league, archived leagues, leagues you manage. `getMyLeagues`, `getMyInvites` |
| `/leagues/:id/players` | [PlayersView.vue](../Front/src/views/PlayersView.vue) | Standings table. `getLeague`, `getPlayers` |
| `/leagues/:id/players/:pid` | [PlayerView.vue](../Front/src/views/PlayerView.vue) | Player page: [PlayerCard](../Front/src/components/player/PlayerCard.vue) + tabs in [components/player/](../Front/src/components/player) (Overview, Matches, Roster, Painting). `?tab=` picks the tab. |
| `/leagues/:id/matches` | [MatchesView.vue](../Front/src/views/MatchesView.vue) | Current round + history, each game a [MatchItem](../Front/src/components/matches/MatchItem.vue). `getLeagueMatches` |
| `/leagues/:id/rules` | [RulesView.vue](../Front/src/views/RulesView.vue) | The league's rules (Markdown, shown as plain text via [RulesText](../Front/src/components/RulesText.vue)). `getRules` |
| `/invites` | [InvitesView.vue](../Front/src/views/InvitesView.vue) | Managers: send link or direct invites, list and revoke them |
| `/manage?league=&tab=` | [ManageView.vue](../Front/src/views/ManageView.vue) | Managers: tabs in [components/manage/](../Front/src/components/manage) (Paint points, Pairings, Disputes, League points, Rules) |
| `/admin` | [AdminView.vue](../Front/src/views/AdminView.vue) | Admins: leagues (create via [CreateLeagueDialog](../Front/src/components/admin/CreateLeagueDialog.vue), delete), accounts |
| `/login`, `/register`, `/reset-password` | `LoginView`, `RegisterView`, `ResetPasswordView` | Sign-in, joining from an invite link, setting a new password |

**Who sees which buttons:** the API tells the page (`isMe`, `canEdit`, `canSubmit`, `canUpload` on the responses). A
page never works out permissions itself, and the API checks again on every action.

## Shared state: Pinia stores

Stores live in [src/stores/](../Front/src/stores). They're all "setup stores" (a function returning refs and
functions). Use `storeToRefs(store)` to pull refs out without losing reactivity.

| Store | Holds | Notes |
|---|---|---|
| [auth.ts](../Front/src/stores/auth.ts) | `user` (the `Me` from the API: id, name, isAdmin, leagues and roles), `isSignedIn`, `canInvite` | `load()` runs once per page load (the router waits for it); `login`, `register`, `logout` |
| [league.ts](../Front/src/stores/league.ts) | `selectedId` (the league you're looking at, saved per player in localStorage), `mine` (your leagues) | `loadMine()` shares one request between pages; `defaultLeague(allowed?)` picks the league a page opens when the URL doesn't say. **Every page that needs "which league?" uses this, don't write your own.** |
| [notifications.ts](../Front/src/stores/notifications.ts) | the bell's items, counts | Polls `GET /api/notifications` every 60 s; `matchesChanged` / `invitesChanged` counters tell open pages to reload after you confirm, dispute or answer an invite |
| [theme.ts](../Front/src/stores/theme.ts) | `mode` (system / light / dark), `resolved` | Writes `<html data-theme="…">`; [index.html](../Front/index.html) has the same logic so the first paint is right |

## Talking to the API

All calls go through [src/api/client.ts](../Front/src/api/client.ts). Components never call `fetch`.

- `request()` (top of the file) adds the JSON headers, sends the cookie, and on an error throws an **`ApiError`**
  with `status`, a ready-to-show `message` (the API's ProblemDetails `detail`), `fieldErrors` for form validation and
  a `type` for special cases (e.g. `already-member`).
- `errorMessage(e, fallback)` gives you the API's message or your fallback (network down).
- Then one small exported function per endpoint, grouped by area, each with its response types right beside it, for
  example:
  ```ts
  export const getPlayers = (leagueId: number) => apiGet<PlayerListItem[]>(`/leagues/${leagueId}/players`)
  export const confirmMatch = (matchId: number) => apiPost<void>(`/matches/${matchId}/confirm`)
  ```
- The types mirror the C# records in [Back/LeagueApi/Contracts/](../Back/LeagueApi/Contracts) field for field (the API
  sends camelCase JSON, enums as strings). **When you change a contract on one side, change the other.**
- Limits shared with the API are constants here too (`INVITE_NOTE_MAX`, `SETTLE_MESSAGE_MAX`, `MAX_PHOTO_BYTES`, …).

## Components, composables and utils

Shared components in [src/components/](../Front/src/components):

| Component | Use it for |
|---|---|
| [ModalDialog.vue](../Front/src/components/ModalDialog.vue) | **every pop-up.** Handles focus (moves in, comes back), Esc, backdrop click, `role="dialog"`/`alertdialog`. Parent shows it with `v-if` and closes on `@close`. Mark the field to focus with `data-autofocus`. |
| [LeagueSelector.vue](../Front/src/components/LeagueSelector.vue) | the league switcher in the corner of league pages |
| [NotificationBell.vue](../Front/src/components/NotificationBell.vue) | the bell, red dot and drop-down (confirm / dispute / mark as read) |
| [PageSkeleton.vue](../Front/src/components/PageSkeleton.vue) | loading placeholders shaped like each page (one layout per page) |
| [PhaseSteps.vue](../Front/src/components/PhaseSteps.vue) | the 500 / 1000 / 1500 / 2000 phase marker |
| [RulesText.vue](../Front/src/components/RulesText.vue) | renders parsed rules as plain text elements (never `v-html`) |

Feature folders: `player/` (card, Elo chart, the four tabs, `results.ts` for result labels), `manage/` (the five Manage
tabs), `matches/` (`MatchItem`), `admin/` (`CreateLeagueDialog`).

[src/composables/useDismiss.ts](../Front/src/composables/useDismiss.ts): closes a drop-down on outside click, Esc or
page change (used by the bell and the league selector). Reuse it for any new drop-down.

[src/utils/format.ts](../Front/src/utils/format.ts): all date and number formatting. Use these instead of writing
your own: `shortDate`, `dateTime`, `relativeDay`, `longDay`, `dayOnly`, `dateRange`, `deadline`, `timeLeft`, `elo`,
`eloChange`, `signed`, `plural`, `recordText`, `armyLine` ("faction · disposition"), `leagueSubLine`, `roundLine`.

[src/utils/markdown.ts](../Front/src/utils/markdown.ts): reads a rules file into blocks (`parseRules`), heading ids
(`headingAnchors`) and a "what changed" summary for the Manage → Rules preview.

## Patterns you'll see everywhere

**Loading data when the URL changes**, with a guard so a slow old answer can't overwrite a newer one
([PlayersView.vue](../Front/src/views/PlayersView.vue)):
```ts
// Load the league's players whenever the league in the address changes (the selector navigates).
watch(
  leagueId,
  async (id) => {
    let stale = false
    onWatcherCleanup(() => (stale = true))   // a newer league was picked: drop this answer
    loading.value = true
    error.value = ''
    try {
      const [lg, list] = await Promise.all([api.getLeague(id), api.getPlayers(id), leagueStore.loadMine()])
      if (stale) return
      league.value = lg
      players.value = list
    } catch (e) {
      if (stale) return
      error.value = 'Could not load the players.'
    } finally {
      if (!stale) loading.value = false
    }
  },
  { immediate: true },
)
```
([PlayerView.vue](../Front/src/views/PlayerView.vue) does the same with a counter, `loadId`.)

**Every page has three states**: loading (a `PageSkeleton`), an error message, and content (with a friendly empty
state, e.g. "No disputes right now."). Don't leave a blank screen.

**Tabs and filters live in the URL** (`?tab=matches`, `?league=4`) with `router.replace`, so Back/Forward and links
work.

**Forms**: `v-model` on inputs, a computed "can submit" flag, a confirmation pop-up for anything that changes a
result, and the API's error shown with `errorMessage(e, '…')`.

## Styling

Read [Front/DESIGN.md](../Front/DESIGN.md) first. In short:
- **Colours only through tokens** from [src/assets/palette.css](../Front/src/assets/palette.css) (`var(--surface)`,
  `var(--text-muted)`, `var(--tone-good-bg)` …). Never the raw scales (`--rust-500`) and never a
  `[data-theme='dark']` rule in a component: if something needs its own dark colour, add a token.
- Shared classes are in [src/assets/league.css](../Front/src/assets/league.css): cards, pills (`.pill-win`, `.pill-loss`
  …), buttons, tables, `.dialog`, `.display`.
- Display font **Barlow Condensed** for `h1`/`h2`, stat numbers, ranks and the brand; the system font for everything
  else. Numbers use `tabular-nums`.
- Component styles are `<style scoped>`. To style a child component's root (e.g. a `ModalDialog` panel class) use
  `:deep(.my-class)`.
- Stat tiles are always in the order **Rank, League points, Record, Elo**.
- Check both themes, at 1440×900 and 390×844, and run `node scripts/check-contrast.mjs` after colour changes.

## Vue rules

The owner's rules for all new and changed code:
1. Composition API with `<script setup>` only. No Options API in new code.
2. Never mutate props. Emit an event or use `defineModel`.
3. Use `computed` for derived state. A `watch` needs a comment explaining why.
4. Shared state goes in Pinia (`src/stores`). No new global reactive objects.
5. No new composable if one with the same purpose exists in `src/composables`.
6. Use `v-model` on our form components; don't wire value and input by hand.
7. Never call `fetch` in a component; use the API layer (`src/api/client.ts`).

## Recipes

**Add an API call**
1. Find (or write) the endpoint in the API ([Backend.md › Recipes](Backend.md#recipes)).
2. In [client.ts](../Front/src/api/client.ts), in the section for that area: add the response type (copy the C# record
   from `Back/LeagueApi/Contracts`, camelCase) and a one-line function using `apiGet` / `apiPost` / `apiPut` /
   `apiDelete` / `apiUpload`.
3. Call it from the view or store with `try { … } catch (e) { error.value = errorMessage(e, '…') }`.

**Add a page**
1. Create `src/views/SomethingView.vue` (`<script setup lang="ts">`), following the loading pattern above.
2. Add the route in [router/index.ts](../Front/src/router/index.ts) with a comment, lazy-loaded
   (`component: () => import(...)`), and `meta` (`public`, `adminOnly`, `section` for the header highlight).
3. If it belongs to a league, put the id in the path (`/leagues/:leagueId(\\d+)/…`) so the league store selects it;
   if it should open "the current league", use `leagueStore.defaultLeague()`.
4. Add a `PageSkeleton` layout for it, a header link in [App.vue](../Front/src/App.vue) if needed (desktop and the
   phone menu), and a row in [Front/README.md](../Front/README.md).

**Add a pop-up**: wrap the content in `<ModalDialog labelledby="my-title" @close="open = false">` inside
`v-if="open"`, give the heading `id="my-title"`, and put `data-autofocus` on the first field (or the safe button for
a warning).

## Gotchas

- **Time zones**: the API sends UTC ISO strings; format them only with the helpers in `utils/format.ts` (they use the
  browser's time zone). When sending a date the user typed, convert as the existing forms do (see
  `CreateLeagueDialog.vue`, which sends the browser's time-zone name).
- **Rules Markdown is never HTML.** It's parsed into blocks and rendered as text, so nobody can inject markup.
- **A league without phases** (`usesPhases === false`) has no painting at all: hide paint UI and phase labels, show
  "Round 3 of 8" instead.
- **Don't trust a hidden button.** If a player shouldn't do something, the API must refuse it; hiding is just polite.
- The dev server log is `Front/dev-server.log` when started via `start-site.cmd`; it runs with `--strictPort`, so if
  port 5173 is taken it stops instead of moving.
