# league-frontend

Vue 3 + TypeScript front end for the league site. In development, Vite forwards `/api` to the .NET API on
http://localhost:5008 (start it first: `cd Back\LeagueApi` then `dotnet run --launch-profile http`).

## Pages

| URL | What |
|---|---|
| `/` | your own Player page in your most recently started league; My leagues if you're not in one yet (signed out: sign in first, then back here) |
| `/leagues` | My leagues: a banner for each league invite sent to you (Join league / Decline), your active leagues as cards, finished ones in a collapsed Archived list; site admins also get "Leagues you manage" (`GET /api/me/leagues`, `GET /api/me/invites`) |
| `/players` | the header's Players link: opens your most recently started active league |
| `/leagues/:leagueId/players` | Players: everyone in the league ranked by league points, with a league switcher in the corner (active leagues first, finished ones greyed); a finished league shows its final standings |
| `/matches` | the header's Matches link: opens the same league as Players |
| `/leagues/:leagueId/matches` | Matches: the current round with its "play by" deadline and status of each game, then the history with one collapsible section per round (collapsed on All matches, open on My matches; scrolls inside the card). Player names link to their Player page; pasted rosters open in a pop-up (`GET /api/leagues/{id}/matches`) |
| `/leagues/:leagueId/players/:playerId` | Player page: card, then Overview / Matches / Roster / Painting tabs (`?tab=matches` …) |
| `/login` | sign in. No way to register here: accounts are invite-only. Shows "You've signed out" after Sign out, and "Sign in to see that page" when a signed-out visitor opened another page (they go back to it after) |
| `/register?code=…` | the page an invite link opens: create an account, or sign in and join (`?mode=signin`), or join with one click if signed in; says why a link no longer works |
| `/invites` | managers: send a link or invite someone who already has an account, and manage invites (players see a no-access message) |
| `/manage?league=…&tab=…` | league managers and site admins: **Paint points** (score each player's before/after photos from a dropdown; scoring closes their uploads), **Pairings** (the league's plan: round robin until its Swiss-from limit, then Swiss; pairing happens by itself on the server. Shows the plan, **Change plan** to move where Swiss starts, the round-robin **Future pairings**, and, when Swiss is next, the games still open with **Record no-show**), **Disputes** (the open disputes with the count in the tab label; choose one to see what was entered, who disputed it and why, and settle it: keep the result, change the score, record a no-show or void the game, with an optional message to both players), **League points** (deduct or award 1–10 with a public reason, and the history), **Rules** (import a .md file, preview, publish a new version). No Paint tab in a league without phases (`/api/leagues/{id}/manage/…`) |
| `/rules` | header "Rules" link: the selected league's rules, like `/players` |
| `/leagues/:leagueId/rules` | the league's rules as last published, for every member, with a section list that stays put (left column on desktop, a bar under the header on phones) and Return to top (`GET /api/leagues/{id}/rules`) |
| `/admin` | site admins only: create and delete leagues, manage accounts (site admin, league roles, password reset links, delete). **Create league** asks for a start date, round length and phases (each a summary, "500 points · 4 rounds / Win 3 · Draw 2 · Loss 1 · Paint 3 · Elo K 5", opened one at a time to edit), or a number of rounds and one set of scoring with **Use phases** off, **Swiss from** (pairings: round robin until the first phase at that points limit, then Swiss; default 2000), and shows the projected end (11:59 PM on the last round's last day, in your time zone) |
| `/reset-password` | where a password reset link from the Admin page lands (works signed out) |

The header on every page: **My leagues · Players · Matches · Invites · Manage** (Invites and Manage for managers; plus **Admin** for site admins), the theme switch,
the notification bell (checks every minute) and your name. The brand goes to `/`, your own Player page.

## Where things are

- `src/api/client.ts`: every API call and its response types
- `src/stores/auth.ts`: the signed-in user
- `src/stores/notifications.ts`: the bell (list, confirm, dispute, mark as read)
- `src/stores/league.ts`: the selected league, shared across the site. Opening any league page selects it; the header's Players / Matches links, the league switchers and the Invites page start from it (saved per player in this browser)
- `src/components/NotificationBell.vue`: bell, red dot and drop-down
- `src/components/LeagueSelector.vue`: the league switcher on the Players and Matches pages
- `src/components/PhaseSteps.vue`: the phase marker (500 / 1000 / 1500 / 2000)
- `src/components/PageSkeleton.vue`: loading placeholders in the shape of each main page
- `src/views/MatchesView.vue` and `src/components/matches/MatchItem.vue`: the Matches page and one game in it
- `src/views/ManageView.vue` and `src/components/manage/`: the Manage page and its four tabs
- `src/views/RulesView.vue`, `src/components/RulesText.vue` and `src/utils/markdown.ts`: league rules, read from Markdown as plain text (never HTML)
- `src/views/PlayerView.vue`: loads the Player page data and shows the tabs
- `src/components/player/`: the card, Elo chart and the four tabs
- `DESIGN.md`: the design direction (type, colour tokens, pills, dark mode, content states); read it before UI work
- `scripts/check-contrast.mjs`: checks every colour token pair in both themes (`node scripts/check-contrast.mjs`)
- `src/assets/palette.css`: colours (light and dark); `src/assets/league.css`: shared cards, pills, buttons, tables, display font
- `src/assets/fonts/`: Barlow Condensed (display font, self-hosted, SIL OFL)
- `src/utils/format.ts`: dates, Elo and +/− formatting

Edit, submit and upload buttons only show on your own page (the API's `isMe`, `canEdit`, `canSubmit`, `canUpload`),
and the API checks again on every action.

## Recommended IDE Setup

[VS Code](https://code.visualstudio.com/) + [Vue (Official)](https://marketplace.visualstudio.com/items?itemName=Vue.volar) (and disable Vetur).

## Recommended Browser Setup

- Chromium-based browsers (Chrome, Edge, Brave, etc.):
  - [Vue.js devtools](https://chromewebstore.google.com/detail/vuejs-devtools/nhdogjmejiglipccpnnnanhbledajbpd)
  - [Turn on Custom Object Formatter in Chrome DevTools](http://bit.ly/object-formatters)
- Firefox:
  - [Vue.js devtools](https://addons.mozilla.org/en-US/firefox/addon/vue-js-devtools/)
  - [Turn on Custom Object Formatter in Firefox DevTools](https://fxdx.dev/firefox-devtools-custom-object-formatters/)

## Type Support for `.vue` Imports in TS

TypeScript cannot handle type information for `.vue` imports by default, so we replace the `tsc` CLI with `vue-tsc` for type checking. In editors, we need [Volar](https://marketplace.visualstudio.com/items?itemName=Vue.volar) to make the TypeScript language service aware of `.vue` types.

## Customize configuration

See [Vite Configuration Reference](https://vite.dev/config/).

## Project Setup

```sh
npm install
```

### Compile and Hot-Reload for Development

```sh
npm run dev
```

### Type-Check, Compile and Minify for Production

```sh
npm run build
```

### Lint with [ESLint](https://eslint.org/)

```sh
npm run lint
```

Armies are shown as "faction · force disposition" everywhere (`armyLine` in `src/utils/format.ts`). The roster form sets a
player's usual disposition; the result form records the one each army used in that game.
