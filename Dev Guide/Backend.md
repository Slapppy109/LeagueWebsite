# Backend guide (`Back/`)

← [Dev Guide home](README.md) · [Frontend](Frontend.md) · [Database](Database.md)

The API is ASP.NET Core on .NET 10, with controllers (not minimal APIs), EF Core over SQLite, ASP.NET Identity for
accounts and a cookie for sign-in. It owns every game rule and checks every permission. The full endpoint list and
rule details: [Back/README.md](../Back/README.md).

## Contents
1. [Running and testing](#running-and-testing)
2. [Folder tour](#folder-tour)
3. [Startup: Program.cs](#startup-programcs)
4. [How a request is handled](#how-a-request-is-handled)
5. [Controllers](#controllers)
6. [Game rules (Domain)](#game-rules-domain)
7. [Services](#services)
8. [The result lifecycle](#the-result-lifecycle)
9. [Pairing and rounds](#pairing-and-rounds)
10. [Background jobs](#background-jobs)
11. [Accounts, roles and permissions](#accounts-roles-and-permissions)
12. [Time](#time)
13. [Tests](#tests)
14. [Recipes](#recipes)
15. [Gotchas](#gotchas)

---

## Running and testing

```
cd Back\LeagueApi
dotnet run --launch-profile http     # http://localhost:5008, GET /api/health says whether the database is readable
cd Back
dotnet test                          # all tests (about 130), a few seconds
```
In Development the OpenAPI document is at `/openapi/v1.json`. The file
[LeagueApi.http](../Back/LeagueApi/LeagueApi.http) has ready-made requests for VS Code / Rider. The API reads the
database from `ConnectionStrings:League` in [appsettings.json](../Back/LeagueApi/appsettings.json)
(default `Database/league.db`) and refuses to start if the file is missing or its schema version is wrong.

## Folder tour

```
Back/
├─ global.json                 makes `dotnet test` use Microsoft Testing Platform (needed for xUnit v3)
├─ LeagueApi/
│  ├─ Program.cs               all setup: services, sign-in, rate limits, background job, startup checks
│  ├─ Controllers/             HTTP endpoints, one class per area (thin: check, call, return)
│  ├─ Contracts/               request and response records = the JSON the site sees
│  ├─ Domain/                  pure game rules, no database: Elo, scoring, rosters, pairing, round timing
│  ├─ Services/                rules that read/write the database: results, pairing, schedule, invites, jobs
│  ├─ PlayerPage/              read models: load a league once, build the Player / Matches / My leagues responses
│  ├─ Auth/                    invite codes, roles, first-run admin invite, rate-limit names
│  ├─ Data/
│  │  ├─ LeagueDbContext.cs    the EF Core context, the schema version check
│  │  ├─ Entities/             one class per table
│  │  ├─ Configurations/       one EF mapping per entity (table, keys, relationships)
│  │  ├─ Enums/                statuses and roles, stored as text
│  │  └─ Views/                read-only rows for the SQL views (standings, records)
│  └─ App_Data/                photos and sign-in keys on disk (git-ignored)
└─ LeagueApi.Tests/            xUnit v3 tests
```

The layering rule: **Controllers → Services / PlayerPage builders → Domain + Data**. Domain code never touches the
database, so it's easy to test. Controllers hold no game rules.

## Startup: Program.cs

[Program.cs](../Back/LeagueApi/Program.cs), top to bottom:
1. **Database**: SQLite in read-write mode (it never creates the file) with foreign keys on.
2. **Sign-in**: ASP.NET Identity (email = user name, passwords ≥ 10 characters, lock-out for 15 minutes after 5 wrong
   tries) and the `league.auth` cookie (HttpOnly, SameSite=Strict, https-only outside Development, 30 days sliding).
   Cookies are re-checked against the database every minute, so deleting an account or changing a role takes effect
   quickly. The API answers 401/403 instead of redirecting to a login page.
3. **Every endpoint needs a signed-in user** (fallback policy) unless it's marked `[AllowAnonymous]`.
4. **Reverse proxy** headers, and **rate limits** on sign-in/register and on the invite preview.
5. **League services**: `TimeProvider.System` (the clock), `CurrentPlayer`, `LeagueInvites`, `MatchWorkflow`,
   `PhotoStorage`, `BeforePhotoRequests`, `LeagueSchedule`, `MatchPairing`, `RoundStartNotices`, and the one
   background job, `LeagueJobsService`.
6. JSON sends enums as text (`"Active"`).
7. At startup: the **schema version check** (`LeagueDbContext.SchemaProblemAsync`), then
   [Auth/FirstRunSetup.cs](../Back/LeagueApi/Auth/FirstRunSetup.cs), which creates the Admin role and, on an empty
   site, prints a one-time admin invite in the console.

## How a request is handled

Take `POST /api/matches/{id}/confirm`:

1. Routing finds [MatchesController.Confirm](../Back/LeagueApi/Controllers/MatchesController.cs). The cookie was
   already checked by the authorization middleware.
2. The controller gets the caller's player id from
   [CurrentPlayer](../Back/LeagueApi/Services/CurrentPlayer.cs) (`GetIdAsync(User)`) and calls
   `MatchWorkflow.ConfirmAsync(matchId, me)`.
3. The service checks the rules ("only the players in this game", "not already confirmed") and returns a
   **`StepResult`** ([Services/StepResult.cs](../Back/LeagueApi/Services/StepResult.cs)): `Success`, or a status code
   plus a message for the user (`NotFound`, `Forbidden`, `Conflict`, `Invalid`).
4. The controller returns `204 No Content`, or `result.ToProblem(this)`: an RFC 7807 **ProblemDetails** JSON body
   with the message in `detail`. The site shows that text as-is.

Read endpoints (Player page, Matches page, My leagues) work differently. They load everything for a league once
([PlayerPage/PlayerPageData.cs](../Back/LeagueApi/PlayerPage/PlayerPageData.cs),
[LeagueMatchesBuilder.LoadAsync](../Back/LeagueApi/PlayerPage/LeagueMatchesBuilder.cs)) and then call **pure static
builder functions** ([PlayerPageBuilder.cs](../Back/LeagueApi/PlayerPage/PlayerPageBuilder.cs),
[MyLeaguesBuilder.cs](../Back/LeagueApi/PlayerPage/MyLeaguesBuilder.cs)) that shape the response. The builders take
`nowUtc` as a parameter, so tests can pass any time.

**Conventions**
- Request and response types are C# `record`s in [Contracts/](../Back/LeagueApi/Contracts), mirrored in the site's
  `client.ts`. Changing one means changing both.
- Every async method takes a `CancellationToken` (named `ct`) and passes it on.
- Validation errors: `StepResult.Invalid("…")` in services, `Problem(detail: "…", statusCode: 400)` in controllers, or
  `ModelState.AddModelError` + `ValidationProblem` for multi-field forms (Create league, register).
- Comments explain *why*, and every class has a summary of what it's for. Keep it that way.

## Controllers

| Controller | Route | What |
|---|---|---|
| [AuthController](../Back/LeagueApi/Controllers/AuthController.cs) | `/api/auth` | register (with an invite code), login, logout, me, reset password |
| [LeaguesController](../Back/LeagueApi/Controllers/LeaguesController.cs) | `/api/leagues` | league list and one league's details |
| [MyLeaguesController](../Back/LeagueApi/Controllers/MyLeaguesController.cs) | `/api/me/leagues` | the My leagues page |
| [PlayersController](../Back/LeagueApi/Controllers/PlayersController.cs) | `/api/leagues/{id}/players` | standings and every part of the Player page |
| [LeagueMatchesController](../Back/LeagueApi/Controllers/LeagueMatchesController.cs) | `/api/leagues/{id}/matches` | the Matches page |
| [MatchesController](../Back/LeagueApi/Controllers/MatchesController.cs) | `/api/matches/{id}` | submit result, report no-show, confirm, dispute |
| [RosterController](../Back/LeagueApi/Controllers/RosterController.cs) | `/api/leagues/{id}/roster` | save your roster |
| [PaintingController](../Back/LeagueApi/Controllers/PaintingController.cs), [PhotosController](../Back/LeagueApi/Controllers/PhotosController.cs) | `…/phases/{id}/painting`, `/api/photos` | upload and serve paint photos |
| [NotificationsController](../Back/LeagueApi/Controllers/NotificationsController.cs) | `/api/notifications` | the bell: list, count, mark read, ignore; bell titles (`TitleFor`) |
| [InvitesController](../Back/LeagueApi/Controllers/InvitesController.cs) | `/api/invites`, `/api/me/invites` | create, list, revoke, renew, preview, accept, decline |
| [ManageController](../Back/LeagueApi/Controllers/ManageController.cs) | `/api/leagues/{id}/manage` | paint points, adjustments, pairings, manager no-show, disputes, rules |
| [RulesController](../Back/LeagueApi/Controllers/RulesController.cs) | `/api/leagues/{id}/rules` | the published rules, for players |
| [AdminController](../Back/LeagueApi/Controllers/AdminController.cs) | `/api/admin` (admins only) | create and delete leagues, accounts, roles, reset links |
| [HealthController](../Back/LeagueApi/Controllers/HealthController.cs) | `/api/health` | is the API up, and can it read the database |

## Game rules (Domain)

Pure functions in [Domain/](../Back/LeagueApi/Domain), each with tests. Change rules here, not in controllers.

| File | Rule |
|---|---|
| [EloCalculator.cs](../Back/LeagueApi/Domain/EloCalculator.cs) | Elo, with the change scaled by the VP margin and damped when the favourite wins; the formula is in the summary comment |
| [MatchScoring.cs](../Back/LeagueApi/Domain/MatchScoring.cs) | win/loss/draw from VP, league points from the phase |
| [RosterRules.cs](../Back/LeagueApi/Domain/RosterRules.cs) | when a roster can be edited (phase active, not locked, nothing awaiting confirmation, last game a loss/draw/your no-show), with the reason shown to the player |
| [RoundRobin.cs](../Back/LeagueApi/Domain/RoundRobin.cs) | the circle method; `BestStart` picks the start that repeats the fewest earlier games |
| [Swiss.cs](../Back/LeagueApi/Domain/Swiss.cs) | rank by wins then Elo, avoid rematches, bye to the lowest-ranked player with the fewest byes |
| [RoundTiming.cs](../Back/LeagueApi/Domain/RoundTiming.cs) | when a round starts: its deadline minus the round length, i.e. midnight local on its first day |
| [Links.cs](../Back/LeagueApi/Domain/Links.cs) | battle report and list links must be https |
| [NotificationTypes.cs](../Back/LeagueApi/Domain/NotificationTypes.cs) | every bell item type name, in one place (the site compares some of them too) |

## Services

In [Services/](../Back/LeagueApi/Services). Registered in Program.cs and injected through constructors (C# primary
constructors, e.g. `public class MatchWorkflow(LeagueDbContext db, ILogger<MatchWorkflow> logger, TimeProvider clock)`).

| Service | Job |
|---|---|
| [MatchWorkflow](../Back/LeagueApi/Services/MatchWorkflow.cs) | the [result lifecycle](#the-result-lifecycle): submit, no-show, confirm, dispute, settle, Elo |
| [MatchPairing](../Back/LeagueApi/Services/MatchPairing.cs) | [automatic pairing](#pairing-and-rounds), closing rounds at their deadline, the Pairings tab's view |
| [LeagueSchedule](../Back/LeagueApi/Services/LeagueSchedule.cs) | moves leagues and phases Draft → Active → Finished on their dates |
| [RoundStartNotices](../Back/LeagueApi/Services/RoundStartNotices.cs) | the "New game" bell notice when a round starts |
| [BeforePhotoRequests](../Back/LeagueApi/Services/BeforePhotoRequests.cs) | asks every player for a before photo when a phase starts |
| [LeagueInvites](../Back/LeagueApi/Services/LeagueInvites.cs) | invite status, joining a league from an invite, invite notifications |
| [LeagueManagers](../Back/LeagueApi/Services/LeagueManagers.cs) + [SiteAdmins](../Back/LeagueApi/Services/SiteAdmins.cs) | **every** "who manages this league?" check |
| [LeagueDeletion](../Back/LeagueApi/Services/LeagueDeletion.cs) | deletes a league and everything in it (raw SQL, one transaction) |
| [PhotoStorage](../Back/LeagueApi/Services/PhotoStorage.cs) | photo files on disk; checks a file really is JPEG/PNG/WebP by its first bytes |
| [CurrentPlayer](../Back/LeagueApi/Services/CurrentPlayer.cs) | the signed-in user's player id |
| [LeagueJobsService](../Back/LeagueApi/Services/LeagueJobsService.cs) | the [background job](#background-jobs) |

## The result lifecycle

All in [MatchWorkflow.cs](../Back/LeagueApi/Services/MatchWorkflow.cs). A game (a `Matches` row) moves like this:

```mermaid
stateDiagram-v2
    [*] --> Scheduled: drawn by MatchPairing
    Scheduled --> Played: SubmitResultAsync / ReportNoShowAsync (a player)
    Scheduled --> Confirmed: RecordNoShowAsync (manager)
    Scheduled --> Cancelled: round ended, nobody entered it / account deleted
    Played --> Confirmed: ConfirmAsync (opponent, or automatic*)
    Played --> Disputed: DisputeAsync (opponent)
    Disputed --> Confirmed: SettleDisputeAsync Keep / Change / NoShow (manager)
    Disputed --> Cancelled: SettleDisputeAsync Void (manager)
    Confirmed --> [*]
```
\* automatic: a no-show report after 48 hours, a result still waiting when its round closes, or a result waiting on
an opponent whose account was deleted.

"Confirmed" isn't a separate status value: it's `Status = 'Played'` with `ConfirmedAt` set (see
[Database.md](Database.md#the-matches-table)). The key private helpers:
- `ApplyScore`, `ApplyNoShow`, `MarkSubmitted`: set the score, winner and league points (the only places that do).
- `LockResultAsync`: sets `ConfirmedAt` and, for played games, applies Elo (writes `RatingHistory`, updates
  `LeagueMembers.CurrentElo`). No-shows never change Elo.
- `RoundStartedAsync`: nobody can enter a result before the game's round starts.
- Each step adds bell notifications and resolves the old action items for that game.

## Pairing and rounds

[MatchPairing.cs](../Back/LeagueApi/Services/MatchPairing.cs) has a long summary comment; read it. The short version:
- Rounds are counted through the whole league in phase order ("round 8 of 16"), from the `PhaseRounds` rows.
- **The plan**: round robin until the first phase whose points limit reaches the league's `SwissFromPoints` (default
  2000), then Swiss to the end. A league without phases is Swiss every round. A manager can move where Swiss starts
  (`SetPlanAsync`) before it begins.
- **Round robin** rounds are all drawn as soon as the league is active, and stay hidden until each round starts.
  Someone who joins during round robin gets the unstarted rounds redrawn with them in (`RedrawForNewMemberAsync`).
- **Swiss** pairs one round at a time, only once every game of the round before is confirmed (or closed).
- **Closing**: from just before Swiss, games still open at a round's deadline are closed: an entered result is
  confirmed, a game nobody entered is cancelled as "not played". Disputes stay open until a manager settles them.
- `SyncAsync` runs every minute. The pure parts (`SwissStart`, `LeagueRounds`, `OpenSlots`, `RoundsToRedraw`) are
  static and tested in `PairingPlanTests` and `RoundTimingTests`.

## Background jobs

[LeagueJobsService.cs](../Back/LeagueApi/Services/LeagueJobsService.cs) is the only background job. When the API
starts, and then every minute, it runs in order: `LeagueSchedule`, `BeforePhotoRequests` (when the schedule changed
something, else every 15 minutes), `MatchPairing`, `RoundStartNotices`, and every 15 minutes the no-show
auto-confirm. Each job runs on its own, so one failing (it's logged) doesn't stop the others. Watch the API console:
each job logs a line when it does something ("Pairing: 12 game(s) drawn or closed.").

## Accounts, roles and permissions

- Accounts are ASP.NET Identity users (`AspNetUsers`). Each has a `Players` row (name, and the id used everywhere
  else).
- **Site admin** = the Identity role `Admin` ([Auth/Roles.cs](../Back/LeagueApi/Auth/Roles.cs)). Controllers check
  `User.IsInRole(Roles.Admin)`; the whole `AdminController` is `[Authorize(Roles = Roles.Admin)]`.
- **League manager** = `LeagueMembers.Role = 'Manager'`. A site admin counts as a manager of every league. Always
  check through [LeagueManagers](../Back/LeagueApi/Services/LeagueManagers.cs): `ManagesAsync`, `LeagueIds`,
  `PlayerIds`.
- **Players** may only act on their own things (their games, roster and photos); each service checks the caller.
- Invite codes are random, shown once, and only their SHA-256 hash is stored
  ([Auth/InviteCodes.cs](../Back/LeagueApi/Auth/InviteCodes.cs)).
- Deleting an account keeps the `Players` row as "Deleted player", so old games, standings and Elo don't change.

## Time

- The API and database store **UTC** only. `DateTime` values read from SQLite are marked UTC by
  [Data/UtcDateTimeConverter.cs](../Back/LeagueApi/Data/UtcDateTimeConverter.cs).
- A round's deadline is 11:59 PM *local* on its last day. It's worked out once from the creator's browser time zone
  when the league is created (`AdminController.CreateLeague`) and stored as UTC.
- `MatchWorkflow` and `MatchPairing` read the time from an injected `TimeProvider` (`clock`); tests swap in a
  `TestClock`. Pure functions take `nowUtc` as a parameter. Use one of these two, not `DateTime.UtcNow`, in anything
  you want to test.

## Tests

[Back/LeagueApi.Tests/](../Back/LeagueApi.Tests), xUnit v3, run with `dotnet test` in `Back`.
- **Pure rule tests**: `EloCalculatorTests`, `MatchScoringTests`, `RosterRulesTests`, `RoundRobinTests`, `SwissTests`,
  `PairingPlanTests`, `RoundTimingTests`, `RoundStartNoticesTests`, `PlayerPageBuilderTests`, `LeagueScheduleTests`,
  `LinksAndInviteCodesTests`. They build objects in memory, call the function and assert.
- **Database tests**: [TestDb.cs](../Back/LeagueApi.Tests/TestDb.cs) builds a private in-memory SQLite database from
  the real scripts in `Database/` (optionally with the sample data) and gives you a `LeagueDbContext`,
  `MatchWorkflow`, `MatchPairing` and a settable clock. See
  [WorkflowDatabaseTests.cs](../Back/LeagueApi.Tests/WorkflowDatabaseTests.cs) for the pattern (results, disputes,
  no-shows, closing a round), plus [LeagueDeletionTests.cs](../Back/LeagueApi.Tests/LeagueDeletionTests.cs) and
  [SchemaVersionTests.cs](../Back/LeagueApi.Tests/SchemaVersionTests.cs).
- Tests that need `Seed/DevTestData.sql` skip themselves when it isn't there (it's git-ignored).
- A new rule or a bug fix gets one test that fails without your change.

## Recipes

**Add an endpoint**
1. Add the request/response `record`s to the matching file in [Contracts/](../Back/LeagueApi/Contracts).
2. Add the action to the controller for that area. Keep it thin: get the caller (`currentPlayer.GetIdAsync`), check
   access (e.g. `LeagueManagers.ManagesAsync` for manager actions), call a service, and return the result or
   `result.ToProblem(this)`.
3. Put any rule in a service (database) or in `Domain/` (pure), with a test.
4. Add the call and its types to the site's `client.ts` ([Frontend.md › Recipes](Frontend.md#recipes)) and a row to
   [Back/README.md](../Back/README.md).

**Add a bell notification**
1. Add the type name to [Domain/NotificationTypes.cs](../Back/LeagueApi/Domain/NotificationTypes.cs).
2. Add its title in `NotificationsController.TitleFor`.
3. Create it where the event happens, with `db.Notifications.Add(new Notification { RecipientPlayerId = …,
   LeagueId = …, Type = …, Message = …, CreatedAt = now, ActionRequired = … })`, saved together with the rest of the
   change.
4. If it asks for an answer (`ActionRequired = true`), make sure something resolves it (`ResolvedAt`) later. The
   database allows only one unresolved item per player, type and game.

**Change a game rule**: change the `Domain/` function and its test first, then check every caller (search for the
class name). Results already stored don't change: league points are frozen on each game when it's entered.

**Add a column or table**: [Database.md › Changing the schema](Database.md#changing-the-schema).

## Gotchas

- **No EF migrations.** Never call `EnsureCreated()` or `Migrate()`; the schema comes from `Database/`. Change both
  the SQL and the entity + configuration.
- **No cascading deletes.** Deleting anything that has children needs explicit steps (see `LeagueDeletion.Steps` and
  `AdminController.DeletePlayer`); a test tells you when a new table is missing from league deletion.
- **Elo applies only on confirmation**, while league points are written when the result is entered. A disputed game
  counts for neither until it's settled.
- **Background work runs once a minute.** After creating a league or a round, allow up to a minute for the job to
  start and pair it (in code, the Manage actions call `MatchPairing.SyncLeagueAsync` straight away).
- **Logs**: in Development the API logs every SQL command; search the console for `fail:` and `warn:`.
