# league-frontend

Vue 3 + TypeScript front end for the league site. In development, Vite forwards `/api` to the .NET API on
http://localhost:5008 (start it first: `cd Back\LeagueApi` then `dotnet run --launch-profile http`).

## Pages

| URL | What |
|---|---|
| `/` | My leagues: a banner for each league invite sent to you (Join league / Decline), your active leagues as cards, finished ones in a collapsed Archived list (`GET /api/me/leagues`, `GET /api/me/invites`) |
| `/players` | the header's Players link: opens your most recently started active league |
| `/leagues/:leagueId/players` | Players: everyone in the league ranked by league points, with a league switcher in the corner (active leagues first, finished ones greyed); a finished league shows its final standings |
| `/matches` | the header's Matches link: opens the same league as Players |
| `/leagues/:leagueId/matches` | Matches: the current round with its "play by" deadline and status of each game, then the history with one collapsible section per round (collapsed on All matches, open on My matches; scrolls inside the card). Player names link to their Player page; pasted rosters open in a pop-up (`GET /api/leagues/{id}/matches`) |
| `/leagues/:leagueId/players/:playerId` | Player page: card, then Overview / Matches / Roster / Painting tabs (`?tab=matches` …) |
| `/login` | sign in. No way to register here: accounts are invite-only. Shows "You've signed out" after Sign out, and "Sign in to see that page" when a signed-out visitor opened another page (they go back to it after) |
| `/register?code=…` | the page an invite link opens: create an account, or sign in and join (`?mode=signin`), or join with one click if signed in; says why a link no longer works |
| `/invites` | managers: send a link or invite someone who already has an account, and manage invites (players see a no-access message) |

The header on every page: **My leagues · Players · Matches · Invites**, the theme switch, the notification bell (checks every
minute) and your name.

## Where things are

- `src/api/client.ts`: every API call and its response types
- `src/stores/auth.ts`: the signed-in user
- `src/stores/notifications.ts`: the bell (list, confirm, dispute, mark as read)
- `src/stores/league.ts`: the selected league, shared across the site. Opening any league page selects it; the header's Players / Matches links, the league switchers and the Invites page start from it (saved per player in this browser)
- `src/components/NotificationBell.vue`: bell, red dot and drop-down
- `src/components/LeagueSelector.vue`: the league switcher on the Players and Matches pages
- `src/views/MatchesView.vue` and `src/components/matches/MatchItem.vue`: the Matches page and one game in it
- `src/views/PlayerView.vue`: loads the Player page data and shows the tabs
- `src/components/player/`: the card, Elo chart and the four tabs
- `src/assets/palette.css`: colours (light and dark); `src/assets/league.css`: shared cards, pills, buttons, tables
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
