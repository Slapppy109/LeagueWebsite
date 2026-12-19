# Dev Guide: start here

Welcome. This guide gets you from "never seen this repo" to "can change it safely" as fast as possible. Read this page
first (about 15 minutes), get the site running, then read the part you'll work on:

| Guide | Covers |
|---|---|
| [Frontend.md](Frontend.md) | The Vue 3 site in `Front/`: pages, router, stores, the API client, components, styling rules |
| [Backend.md](Backend.md) | The ASP.NET Core API in `Back/`: controllers, game rules, background jobs, permissions, tests |
| [Database.md](Database.md) | The SQLite schema in `Database/`: tables, views, conventions, how to change the schema |

The guide explains how things fit together and where to look. The detailed references stay where they are, next to
the code: [Back/README.md](../Back/README.md) lists every endpoint and game rule,
[Front/README.md](../Front/README.md) every page, [Front/DESIGN.md](../Front/DESIGN.md) the look, and
[Database/README.md](../Database/README.md) the schema workflow. When this guide and the code disagree, the code
wins; please fix the guide.

---

## 1. What the site is

A private website for one Warhammer 40,000 club league of 10–20 players, run on the owner's home server. Players
sign in (accounts are invite-only), see where they stand, enter the result of each game, and track their army and
painting. League managers run the league (scores, disputes, rules); site admins create leagues and manage accounts.

Most visits are short and on a phone, right after a game: "is something waiting for me?", "where do I stand?",
"who's next and by when?". Keep that in mind when you change a page.

## 2. The league in 2 minutes (glossary)

You can't read the code without these words. They're used the same way everywhere: UI, API, database.

| Term | Meaning | Where in the code |
|---|---|---|
| **League** | One season, e.g. "Tuesday Night Crusade". Status `Draft` (starting soon) → `Active` → `Finished`. | `Leagues` table, `Data/Entities/League.cs` |
| **Phase** | A stage of a *growth league*: armies grow 500 → 1000 → 1500 → 2000 points. Each phase has its own scoring. A league can also run *without phases* (then it has one hidden phase called "Season"). | `LeaguePhases`, `Leagues.UsesPhases` |
| **Round** | A week (or N days) inside a phase. Every player gets one game per round, or a *bye*. Each round has a **play-by** deadline: 11:59 PM local time on its last day, stored in UTC. | `PhaseRounds`, `Domain/RoundTiming.cs` |
| **Pairing** | Who plays whom. Automatic: **round robin** (everyone meets everyone, drawn ahead) for the early phases, then **Swiss** (one round at a time, similar records meet) from the league's "Swiss from" points limit. | `Services/MatchPairing.cs`, `Domain/RoundRobin.cs`, `Domain/Swiss.cs` |
| **Bye** | A round with no game for you (odd number of players). | worked out, not stored |
| **VP** | Victory points scored *in* a game (0–100). Decides the winner. | `Matches.Player1VP/Player2VP` |
| **LP / league points** | Points *for* a result: win 3, draw 2, loss 1 (a win in the last phase: 5). Plus up to 3 paint points per phase, plus manager adjustments. Rank is by league points. | `Domain/MatchScoring.cs`, `vw_LeagueStandings` |
| **Elo** | A skill rating, starting at 1500. Changes only when a *played* game is confirmed. K-factor per phase (5/10/10/20), scaled by the VP margin. | `Domain/EloCalculator.cs`, `RatingHistory` |
| **Result lifecycle** | One player **submits** the score, the opponent **confirms** (locks it, Elo applies) or **disputes** it (a manager settles it). | `Services/MatchWorkflow.cs` |
| **No-show** | The opponent didn't turn up. The present player wins 80–0 with win LP; no Elo. A player's report confirms itself after 48 hours unless disputed; a manager can also record one. | `MatchWorkflow.ReportNoShowAsync`, `RecordNoShowAsync` |
| **Roster** | A player's army list for a phase (faction, points, list). Only editable at certain times (e.g. after a loss). | `PhaseRosters`, `Domain/RosterRules.cs` |
| **Force Disposition** | An 11th-edition army stance (Take and Hold, Disruption, …). Each roster has a usual one; each game records the one used. | `Data/Enums/ForceDisposition.cs` |
| **Paint points** | Each phase, players upload a *before* and an *after* photo; a manager awards 0–3 points. | `PaintSubmissions`, `PhasePaintPoints`, Manage → Paint points |
| **Manager** | Runs one league (role on `LeagueMembers`). | `Services/LeagueManagers.cs` |
| **Site admin** | Runs the site; counts as a manager of *every* league. | ASP.NET Identity role `Admin`, `Services/SiteAdmins.cs` |
| **Invite** | Accounts and league places come from invites: a one-time **link** (for new people) or a **direct invite** to someone who already has an account. | `Invites`, `Controllers/InvitesController.cs` |
| **The bell** | In-app notifications (no email). *Action* items need an answer (confirm a result); *read* items are updates. | `Notifications`, `Domain/NotificationTypes.cs` |

## 3. How the pieces fit

```mermaid
flowchart LR
    B["Browser<br/>Vue 3 site"] -- "/api/... (JSON, cookie)" --> V["Vite dev server<br/>:5173 (dev only)"]
    V -- proxy /api --> A["ASP.NET Core API<br/>:5008"]
    A -- EF Core --> D[("SQLite<br/>Database/league.db")]
    A -- files --> P["Photos on disk<br/>App_Data/photos"]
    J["LeagueJobsService<br/>(every minute)"] --> A
```

- **Front** (`Front/`): a single-page app. Every screen is a Vue component; all data comes from the API. In
  development Vite serves it on http://localhost:5173 and forwards `/api` to the API
  ([vite.config.ts](../Front/vite.config.ts)). On the server, a reverse proxy serves the built files and passes `/api`
  on ([Back/README.md](../Back/README.md), "On the home server").
- **Back** (`Back/LeagueApi/`): a JSON API. It owns every rule and checks every permission again, whatever the page
  shows. A background job runs every minute: it starts and finishes leagues on their dates, pairs rounds, closes
  rounds at their deadline and sends bell notices.
- **Database** (`Database/`): one SQLite file. The schema is plain SQL scripts (not EF migrations), and the database
  itself refuses bad data with checks and foreign keys.
- Sign-in is an HttpOnly cookie (`league.auth`) that the browser sends automatically; the front end never sees a
  token.

## 4. Repo map

| Path | What |
|---|---|
| [Front/](../Front) | Vue 3 + TypeScript + Vite + Pinia site → [Frontend.md](Frontend.md) |
| [Back/LeagueApi/](../Back/LeagueApi) | ASP.NET Core API, .NET 10, EF Core on SQLite → [Backend.md](Backend.md) |
| [Back/LeagueApi.Tests/](../Back/LeagueApi.Tests) | xUnit v3 tests for the API |
| [Database/](../Database) | Schema scripts, views, sample data → [Database.md](Database.md) |
| `start-dev.cmd`, `start-site.cmd` | Local only (git-ignored): start the API and the site in their own windows |
| `CLAUDE.md` | Local only (git-ignored): the owner's working notes and decisions log |

## 5. First day: get it running

**Install** (Windows):
- .NET 10 SDK — https://dotnet.microsoft.com/download
- Node.js 22.18+ or 24.12+ — https://nodejs.org (see `engines` in [Front/package.json](../Front/package.json))
- The `sqlite3` command-line tool — `winget install SQLite.SQLite`, then open a new terminal
- VS Code with the "Vue (Official)" extension; any C# editor (VS Code C# Dev Kit, Rider or Visual Studio)

**Build a test database** with sample leagues, players and games (from the repo root):
```
cd Database
sqlite3 league.db ".read 00_run_all.sql" ".read Seed/DevTestData.sql"
```
`Seed/DevTestData.sql` is git-ignored (it holds a shared test password), so ask for a copy if you cloned the repo.
Its header lists the test accounts (all `@league.test`; `ash@league.test` is the site admin) and the password.
Never use those accounts or that password anywhere real.

**Start everything**: double-click `start-dev.cmd` in the repo root (it opens the API and the site in two windows),
or by hand:
```
cd Back\LeagueApi
dotnet run --launch-profile http        # API on http://localhost:5008
cd Front
npm install
npm run dev                             # site on http://localhost:5173
```
Open http://localhost:5173 and sign in as `ash@league.test`. If the API window says the database has the wrong
schema version, read the message: it says what to run ([Database.md](Database.md#schema-version)).

**Click around for 10 minutes** before reading code: My leagues → a Player page (all four tabs) → Matches → the bell
→ Manage (all tabs) → Admin. Then sign in as another player (e.g. `kat@league.test`) and see what changes.

## 6. Follow one feature end to end

The best way in is to trace one action through all three layers. Here's "Kat enters the score of her game":

```mermaid
sequenceDiagram
    participant K as Kat's browser
    participant F as Front
    participant A as API
    participant D as Database
    participant S as Sam's browser
    K->>F: Matches tab → Submit result 81–64
    F->>A: POST /api/matches/75/result (api.submitResult)
    A->>A: MatchesController → MatchWorkflow.SubmitResultAsync<br/>(checks, scoring, army snapshot)
    A->>D: UPDATE Matches, INSERT MatchArmies, INSERT Notifications
    A-->>F: 204 No Content
    S->>A: bell polls GET /api/notifications (every minute)
    A-->>S: "Confirm your game" (action item)
    S->>A: POST /api/matches/75/confirm
    A->>A: MatchWorkflow.ConfirmAsync → LockResultAsync<br/>(Elo via EloCalculator)
    A->>D: UPDATE Matches, INSERT RatingHistory, UPDATE LeagueMembers.CurrentElo
```

Open these files side by side and follow it:
1. [Front/src/components/player/MatchesTab.vue](../Front/src/components/player/MatchesTab.vue): the form and the
   confirmation pop-up.
2. [Front/src/api/client.ts](../Front/src/api/client.ts): `submitResult` and `confirmMatch`.
3. [Back/LeagueApi/Controllers/MatchesController.cs](../Back/LeagueApi/Controllers/MatchesController.cs): the four
   result endpoints, each a thin wrapper.
4. [Back/LeagueApi/Services/MatchWorkflow.cs](../Back/LeagueApi/Services/MatchWorkflow.cs): `SubmitResultAsync`,
   `ConfirmAsync`, `LockResultAsync`.
5. [Back/LeagueApi/Domain/EloCalculator.cs](../Back/LeagueApi/Domain/EloCalculator.cs): the Elo formula.
6. [Database/Tables/Matches.sql](../Database/Tables/Matches.sql): the columns and the checks that protect them.
7. [Back/LeagueApi.Tests/WorkflowDatabaseTests.cs](../Back/LeagueApi.Tests/WorkflowDatabaseTests.cs): the same flow as
   tests.

## 7. Before you push

| Changed | Run (all must pass) |
|---|---|
| Front | in `Front`: `npm run type-check`, `npm run lint`, `npm run build`; after any colour change `node scripts/check-contrast.mjs` |
| Back | in `Back`: `dotnet test` (unit tests plus database tests on an in-memory copy of the real schema) |
| Database | `dotnet test` too (the tests build the schema from the scripts), plus the steps in [Database.md](Database.md#changing-the-schema) |

And look at what you changed in the browser: both themes (the switch in the header), at desktop (1440×900) and
phone (390×844) size.

## 8. House rules (short version)

- **The API decides; the page only shows.** Hide a button for people who can't use it, but the API must check too.
- **Times are UTC** in the API and database. The site shows and takes times in the viewer's own time zone (browser
  `Intl`), never a fixed offset.
- **One source per fact.** Shared state in a Pinia store, shared rules in `Back/LeagueApi/Domain`, notification type
  names in `NotificationTypes.cs`, "who manages a league" in `LeagueManagers.cs`. Look before you add a second copy.
- **Plain words for users.** Messages and errors are written for players ("Your opponent has to confirm the result
  you submitted."), and the API's error text is shown as-is.
- Front-end specifics: the 7 Vue rules in [Frontend.md](Frontend.md#vue-rules). Design: [Front/DESIGN.md](../Front/DESIGN.md).

## 9. Where to find… (quick index)

| I want to… | Go to |
|---|---|
| change a page's layout | [Frontend.md › Pages](Frontend.md#pages) |
| add an API call to the site | [Frontend.md › Recipes](Frontend.md#recipes) |
| add or change an endpoint | [Backend.md › Recipes](Backend.md#recipes) |
| change a scoring or Elo rule | [Backend.md › Game rules](Backend.md#game-rules-domain) |
| understand pairing / rounds | [Backend.md › Pairing](Backend.md#pairing-and-rounds) |
| add a bell notification | [Backend.md › Recipes](Backend.md#recipes) |
| add a column or table | [Database.md › Changing the schema](Database.md#changing-the-schema) |
| look at the data directly | [Database.md › Handy queries](Database.md#handy-queries) |
| see every endpoint | [Back/README.md](../Back/README.md) |
