# LeagueApi

ASP.NET Core Web API (.NET 10) for the league site, using EF Core with SQLite.

## Run it
1. Create the database once (from the repo root):
   ```
   cd Database
   sqlite3 league.db ".read 00_run_all.sql"
   ```
2. Start the API:
   ```
   cd Back\LeagueApi
   dotnet run --launch-profile http
   ```
   It listens on http://localhost:5008. `GET /api/health` reports whether the database is readable.

## Tests
`LeagueApi.Tests` (xUnit v3) covers the rules that need no database: Elo (`EloCalculator`), league points
(`MatchScoring`), when a roster can change (`RosterRules`), battle report links (`Links`), invite codes, the league
schedule (`LeagueSchedule.CurrentPhase`) and the Player page builder (current round, painting, leagues without phases,
roster wording), round-robin and Swiss pairings (`RoundRobin`, `Swiss`), when a round starts (`RoundTiming`) and which
rounds can still be paired (`MatchPairing`).

Database tests run the services against a private in-memory SQLite copy of the real schema (`TestDb` builds it from
`Database/00_run_all.sql`, optionally with `Seed/DevTestData.sql`): entering, disputing and settling results, Elo applied
once, manager no-shows, closing a round at its deadline and the next Swiss pairing (`WorkflowDatabaseTests`), and
deleting a league (`LeagueDeletionTests`, which also fails when a table that points at a league has no delete step).
`MatchWorkflow` and `MatchPairing` read the time from .NET's `TimeProvider`, so a test sets "now" with `TestClock`.
Run them from `Back`:
```
dotnet test
```
`Back/global.json` switches `dotnet test` to Microsoft Testing Platform, which the .NET 10 SDK needs for xUnit v3
(without it: "Testing with VSTest target is no longer supported").

## Sign-in and invites
- **Invite-only.** Accounts are created at `/register` with a single-use invite code. Only the SHA-256 hash of a
  code is stored, so a code is shown once when it's created and can't be looked up later.
- **First run:** when the API starts and nobody has registered yet, it creates a one-time admin invite (valid 24 hours)
  and prints it in the console, e.g.
  `No users yet. First-run admin invite code: K7QM-3XPD-9TRW ... Register at http://localhost:5173/register?code=...`
  Whoever registers with it becomes the site **Admin**. Restarting before anyone registers prints a new code and
  cancels the old one.
- **Who can invite:** admins (to any league, or no league) and league managers (to the leagues they manage),
  from the Invites page. An invite with a league makes the new player a member of that league at its starting Elo.
- **Managing invites:** each invite can carry a short "who is it for" note (up to 100 characters). Its status is
  Pending (waiting), Accepted (joined), Expired or Revoked. "New link" revokes an unused invite and makes a fresh
  one for the same league and note that lasts 7 days; the old one shows as replaced. Accepted invites can't be changed.
- **Opening an invite link:** `/register?code=...` asks `GET /api/invites/preview` what to show (league, who sent it,
  expiry, or why the link no longer works). New players create an account there. Players who already have an account
  sign in and join, or join with one click if they're signed in (`POST /api/invites/accept`). If they're already in
  that league the invite is left unused so it can be passed on.
- **Inviting someone who already has an account:** on the Invites page, "Invite someone with an account" lists players
  from your other leagues (admins: everyone). The invite goes to their bell and a banner on My leagues; no link is
  made. They choose Join league or Decline, and the manager sees Joined or Declined (and gets a notification).
- **Session:** an HttpOnly, SameSite=Strict cookie (`league.auth`), 30 days with "Keep me signed in".
  Its encryption keys are stored in `App_Data/keys` (git-ignored), so restarts don't sign everyone out.
- **Private by default:** every endpoint needs a signed-in user unless it's marked `[AllowAnonymous]`
  (only `/api/health`, register, login, logout and reset-password are).
- **Protection:** passwords need at least 10 characters; 5 wrong passwords lock the account for 15 minutes;
  register and login allow 10 requests per minute per IP address.

| Endpoint | Who | What |
|---|---|---|
| `POST /api/auth/register` | anyone with a code | create account, join the invite's league, sign in |
| `POST /api/auth/login` | anyone | sign in |
| `POST /api/auth/logout` | anyone | sign out |
| `GET /api/auth/me` | signed in | current user, admin flag, leagues and roles |
| `POST /api/auth/reset-password` | anyone with a reset link (rate-limited) | set a new password from a link made on the Admin page; returns the email so the page can offer to sign in |
| `GET /api/invites/options` | admin / manager | leagues you can invite to |
| `POST /api/invites` | admin / manager | create an invite: a link (returns the code once), or with `invitedPlayerId` straight to an existing player |
| `GET /api/invites?leagueId=` | admin / manager | recent invites you can see, with note and status (`leagueId` optional) |
| `DELETE /api/invites/{id}` | admin / manager | revoke an unused invite |
| `POST /api/invites/{id}/regenerate` | admin / manager | "New link": revoke an unused invite and create its replacement (returns the new code once) |
| `GET /api/invites/candidates?leagueId=` | admin / manager | players with an account who can be invited straight to the league |
| `GET /api/invites/preview?code=` | anyone (rate-limited) | what the invite link page shows: league, sender, expiry, status; signed in, who you are and whether you're already in |
| `POST /api/invites/accept` | signed in | join the league of a link invite with its code (409 `already-member` leaves it unused) |
| `GET /api/me/invites` | signed in | invites sent straight to you that are still waiting |
| `POST /api/invites/{id}/accept` | the invited player | Join league from a direct invite |
| `POST /api/invites/{id}/decline` | the invited player | Decline a direct invite |

## Player page
Everything below needs a signed-in user. Anyone in the league can **view** any player; the flags that show
buttons (`canEdit`, `canUpload`, `canSubmit`, `canConfirm`) are only ever `true` on your own page, and every action
endpoint works only on **your own** player (the server checks, not just the page).

| Endpoint | What |
|---|---|
| `GET /api/leagues/{leagueId}` | league and its phases (points limit, league points, K-factor, status) |
| `GET /api/leagues/{leagueId}/players` | everyone, in standings order, with each player's W–L–D (wins include wins by default, as on the Player page) |
| `GET /api/leagues/{leagueId}/players/{playerId}` | player card, at a glance, point adjustments, `isMe` |
| `GET …/players/{playerId}/elo-history` | starting Elo plus one point per confirmed game (no-shows are flat), phase bands |
| `GET …/players/{playerId}/matches` | "Next up" game (only once its round has started) and history grouped by phase |
| `GET …/players/{playerId}/rosters` | current roster and every list used in league games (Current / Retired) |
| `GET …/players/{playerId}/painting` | before/after photos and paint points per phase |
| `GET /api/leagues/{leagueId}/matches` | Matches page: the current round (games, "play by" deadline, byes) and every earlier round, newest first; `isMe` / `isMine` mark yours. Only rounds that have started are shown; between rounds the finished round stays current until the next one starts |
| `PUT /api/leagues/{leagueId}/roster` | edit your roster for the active phase (plain text, or one https link) and its usual `forceDisposition` (required) |
| `POST /api/matches/{id}/result` | submit your game's score, optional battle report link, and the force disposition each army used (`myDisposition`, `opponentDisposition`; each defaults to that player's roster). 409 before the game's round has started (no-show reports too) |
| `POST /api/matches/{id}/no-show` | report that your opponent didn't show up |
| `POST /api/matches/{id}/confirm` | confirm the result your opponent submitted |
| `POST /api/matches/{id}/dispute` | dispute it (league managers are notified) |
| `POST /api/leagues/{leagueId}/phases/{phaseId}/painting/before` or `/after` | upload a photo (form field `photo`) |
| `GET /api/photos/{id}` | a stored photo |

### My leagues
`GET /api/me/leagues` returns the signed-in player's leagues in one request: `active` (Active and Draft leagues, as
cards: phase, rank, Elo with this phase's change, league points, record, next game, and `resultToConfirm` when a
result is waiting for them) and `archived` (Finished leagues: dates, final rank, Elo and record, the winner, and
`isChampion`). The numbers are worked out by the same code as the Player page, so the two pages always agree.

### Notifications (the bell)
Only your own notifications are returned or changed.

| Endpoint | What |
|---|---|
| `GET /api/notifications` | everything still in the dropdown, actions first; `hasAny` drives the red dot |
| `GET /api/notifications/count` | just the counts, for checking the red dot |
| `POST /api/notifications/{id}/read` | mark an update as read (removes it). Action items refuse this (409) |
| `POST /api/notifications/{id}/ignore` | decline an action that allows it (`canIgnore`, only the before-photo request); removes it |

- **Action** items (`MatchConfirmationRequested`, `MatchNoShowReported`) have `canConfirm` / `canDispute` and a
  `matchId`: the buttons call `POST /api/matches/{matchId}/confirm` or `/dispute`, which removes the item.
  A no-show item also has `autoConfirmsAt`; the 48-hour auto-confirm removes it too.
- The **before photo** request (`BeforePhotoRequested`) is an action with `uploadBeforePhoto: true` and the phase's id;
  it clears when that before photo is uploaded, or when the player ignores it (`canIgnore`). Either way they aren't
  asked again for that phase, and can still upload from their Painting tab. Match confirmations can't be ignored.
- **Read** items (e.g. `MatchConfirmed`) stay until marked as read.
- **New game** (`MatchScheduled`, a Read item, `Services/RoundStartNotices.cs`): each player is told "Phase 3, round 1
  has started: you play Ana Ruiz" once their game's round starts. Games drawn ahead (a round robin) stay quiet until
  then, the moment the Matches page starts showing them; a game drawn into a round already under way is announced
  within a minute. Checked every minute with the league schedule. A round starts at midnight local time on its first
  day (its deadline minus the round length); only unplayed games of active leagues, before their deadline, are
  announced, each once per player. Byes aren't announced.
- League managers (and site admins) get an action item when a result is disputed. It has no buttons and stays until
  the dispute is settled on the Manage page's Disputes tab.
- Every type name lives in `Domain/NotificationTypes.cs`; `NotificationsController.TitleFor` gives each its title.

### Manage page
A league's managers and site admins (`ManageController`, checked on every call; anyone else gets 403). Everything is
under `/api/leagues/{leagueId}/manage`.

| Endpoint | What |
|---|---|
| `GET …/painting?phaseId=` | every player's before/after photo ids (`GET /api/photos/{id}`) and paint points for a phase (default: the active phase, else the last finished one), with the phase's maximum and `uploadsCloseAt` |
| `PUT …/painting/{playerId}` | `{ phaseId, points }`: score a player's painting, 0 to the phase's `MaxPaintPoints`, or change the score. Needs both photos; closes their uploads for the phase. The player gets a `PaintPointsAwarded` notice |
| `GET …/adjustments` | every league point adjustment, newest first |
| `POST …/adjustments` | `{ playerId, points, reason }`: −10 to 10 league points (not 0; negative deducts) with a public reason of up to 140 characters, counted in the active phase. Elo doesn't change. The player gets a `PointsAdjusted` notice |
| `GET …/pairings` | the league's pairing plan (`PairingPlan`): every round (counted through the league: round 8 of 16), where Swiss starts (`swissStartRound`, and `defaultSwissStartRound` from the league's `SwissFromPoints`; `changed` when a manager moved it), the first round not started yet, the round-robin rounds drawn ahead (`futureRounds`), and, when Swiss is next, the started round it waits for with its games still open (`Entered` / `NotPlayed` / `Disputed`). Pairing itself happens by itself (see Pairings below) |
| `PUT …/pairings/plan` | `{ swissStartRound }`: Swiss from this league round (`null`: back to the league setting). Only rounds that haven't started, and not once Swiss is under way; never without phases. Games drawn for rounds that haven't started are taken back and the plan is drawn again at once |
| `POST …/matches/{matchId}/no-show` | `{ absentPlayerId }`: a manager records a no-show for a game nobody has entered, in a round that has started: the other player wins by the league's no-show score, confirmed at once (no Elo, as for every no-show). Both players get a `MatchNoShowRecorded` notice. If that completes the round, the next Swiss round is paired straight away |
| `GET …/disputes` | every disputed result not yet settled, oldest first (`ManageDispute`): the round, both players, what was entered (VP and winner, or the no-show report), who entered and who disputed it and when, their reason, mission, battle report, and `holdsUpSwiss` when the next Swiss round waits for it. The who/when/why are stored on the match |
| `POST …/disputes/{matchId}` | `{ remedy, player1VP, player2VP, absentPlayerId, message }`: settle it. `Keep` (the entered result stands), `Change` (a new score, 0–100 each; league points and Elo from it), `NoShow` (`absentPlayerId`; the other wins by the no-show score, no Elo) or `Void` (cancelled as not played: no points, no Elo). The result is confirmed by the manager and locked; both players get a `MatchDisputeSettled` notice, with the optional `message` (up to 280 characters); the managers' "Result disputed" actions clear. If the next Swiss round was waiting for it, it's paired straight away. Returns the disputes still open |
| `POST …/rules` | `{ fileName, markdown, notify }`: publish an imported `.md` file (up to 200 KB) as the next rules version (`RuleVersions`). With `notify` (default) everyone else in the league gets a `RulesUpdated` notice |

`GET /api/leagues/{leagueId}/rules` (`RulesController`, any signed-in user): the current rules (version, file name,
Markdown, when and by whom), or 204 when none have been published. The page renders the Markdown and works out what
changed from the previous version itself.

### Admin page
Site admins only (`[Authorize(Roles = Admin)]`). A site admin also manages every league, even ones they don't play in.

| Endpoint | What |
|---|---|
| `GET /api/admin/leagues` | every league: running and starting soon first (latest start first), then finished (latest end first), with players, managers and current phase |
| `POST /api/admin/leagues` | create a league as Starting soon (Draft): see **Creating a league** below. Players join through invites |
| `DELETE /api/admin/leagues/{id}` | delete a league and everything in it (phases, rounds, matches, rosters, paint photos, invites, notifications, memberships) in one transaction; players keep their accounts |
| `GET /api/admin/players` | every account that hasn't been deleted, with last sign-in and their leagues and roles |
| `PUT /api/admin/players/{id}/admin` | make a player a site admin or remove it (not yourself, so there's always an admin) |
| `PUT /api/admin/players/{id}/leagues/{leagueId}/role` | make a player Manager or Player in one of their leagues |
| `POST /api/admin/players/{id}/password-reset` | a one-time reset link (works once, for one day) for the admin to send; `signOutEverywhere` also ends their sessions and blocks sign-in until they use it |
| `DELETE /api/admin/players/{id}` | delete an account (not yourself): sign-in scrubbed and locked, unplayed games cancelled, results waiting for them to confirm confirmed automatically (Elo and points apply), rosters, photos, invites and notifications deleted. The player row stays as "Deleted player" so standings and Elo don't change |

Role and admin changes reach the other person within a minute (their sign-in cookie is re-checked every minute).

#### Creating a league
`POST /api/admin/leagues` takes the league's name, `gameSystem` (Warhammer 40,000 only), a required `startDate`,
`startingElo`, an optional `managerPlayerId` (they join as Manager), `usesPhases`, `roundLengthDays` (1–60), the admin's
browser `timeZone` (IANA, e.g. `America/New_York`) and `phases`, in order. Each phase has `pointsLimit`, `rounds`,
`winPoints` / `drawPoints` / `lossPoints` (league points, 0–20), `maxPaintPoints` (0–20) and `eloKFactor` (1–50).

The API then draws the whole schedule:
- Rounds follow on from the start date, `roundLengthDays` each; the next phase starts the day after the last round of
  the one before. Every round gets a `PhaseRounds` row: `StartsOn` is its first day and `PlayBy` is 11:59 PM on its last
  day in the admin's time zone, stored as UTC (the conversion uses the time zone's rules, so daylight saving is right).
- Each phase gets its first and last day, and the league's `EndDate` is the last round's last day.
- The league then runs itself (`Services/LeagueSchedule.cs`, checked when the API starts and every minute): it stays
  Draft until midnight on the start date, in the admin's time zone, then turns Active with phase 1 Active. Each phase
  stays Active until its last round's `PlayBy`; the next phase starts straight after. After the last deadline, the
  last phase and the league are Finished. Leagues without `RoundLengthDays` (made with SQL) are left to the manager.
- `usesPhases: false` is a league of rounds only: send exactly one phase. It is saved as one phase named "Season", which
  the site doesn't show (games, standings and rosters all belong to a phase). `LeagueDetail`,
  `MyActiveLeague`, `MyManagedLeague`, `AdminLeague` and the invite pages' league info carry `usesPhases` for this.
  Such a league has no painting: its phase gets `MaxPaintPoints` 0, nobody is asked for a before photo, the painting
  endpoint returns `[]` and uploads are refused (409). Pages follow it by round instead: `LeagueDetail` and
  `MyActiveLeague` carry `currentRound` (the active phase's first round whose `PlayBy` hasn't passed, else its last).
  `MyActiveLeague` also carries `nextRoundStartsOn`: the start date of the league's next round that hasn't started yet,
  in any phase (null when none is left or it has no start date); My leagues shows it when you aren't paired.

Dates and times follow one rule everywhere: the API stores and returns UTC, and the site shows them in the viewer's own
time zone.
A site invite with no league is made on the Invites page (`POST /api/invites` with no league).

### Game rules (in `Domain/`)
- **Results:** one player submits, the opponent confirms. League points come from the phase (win 3 / loss 1 /
  draw 2, a 2000-point win 5) and are stored when the result is submitted. Elo changes when it's confirmed.
  Both players' rosters are copied into `MatchArmies` on submit, which is what the roster history shows.
- **Force Disposition (11th edition):** `TakeAndHold`, `Disruption`, `PurgeTheFoe`, `PriorityAssets` or `Reconnaissance`.
  Each roster has the one the player usually picks; each match records the one each army actually used. Everywhere the
  API returns a faction it also returns the disposition beside it (`forceDisposition`, `opponentDisposition`,
  `myDisposition`). It's `null` for rosters and games from before it was recorded.
- **No-shows:** the present player gets `NoShowWinnerScore` (80) VP and win league points, the absent player 0 and 0,
  and Elo doesn't change. It confirms itself after 48 hours unless the absent player disputes it
  (`Services/LeagueJobsService.cs` checks every 15 minutes).
- **Elo** (`Domain/EloCalculator.cs`): standard expected score, scaled by the VP margin (a 20-point win = 1×)
  and damped when the favourite wins by a lot. K comes from the phase (5 / 10 / 10 / 20). The constants are at the
  top of the file if you want to tune them.
- **Rosters** (`Domain/RosterRules.cs`): editable while the phase is active, before your first game, and after a loss,
  a draw or a game you missed. A win locks it until your next game. Not while a result is waiting for confirmation,
  and not if a manager locked it.
- **Photos:** JPEG, PNG or WebP (checked by the file's first bytes), up to 10 MB, stored in `Photos:Path`
  (default `App_Data/photos`, git-ignored). No uploads once paint points are awarded, or once the phase ends: for a league made with the
  form that's its last round's `PlayBy`, sent as `uploadsCloseAt` on the Painting tab, which hides the buttons then.
- **Pairings** (`Domain/RoundRobin.cs`, `Domain/Swiss.cs`, `Services/MatchPairing.cs`, run every minute by
  `LeagueJobsService`; there's no Pull button). The plan: **round robin** until the first phase whose points
  limit is at least the league's `SwissFromPoints` (2000 by default, set on Create league), then
  **Swiss** to the end. A league without phases is Swiss every round. A manager can move where Swiss starts
  (`Leagues.SwissStartRound`, `PUT …/pairings/plan`). Rounds are counted through the whole league in phase order; pairing
  fills the `PhaseRounds` rounds after the last round that has games, skipping finished phases and empty rounds past
  their deadline. Players are the members whose account isn't deleted, seated in the order they joined. Someone who
  joins during round robin (an invite accepted, or signing up with one) has every round-robin round that hasn't started
  drawn again with them in (`MatchPairing.RedrawForNewMemberAsync`); rounds already under way and Swiss rounds stay
  as they are, and nothing is redrawn if a round that hasn't started already has a result.
  Round robin: every round-robin round is drawn as soon as the league is active, all at once (status Scheduled), so the
  Manage page can show them as Future pairings. The circle method gives everyone a different opponent each round and,
  with an odd number, one bye per cycle (byes aren't stored: no game that round means a bye). It starts at the point of
  the cycle that repeats the fewest games already played. Each drawn-ahead round reaches the bells when it starts.
  Swiss: one round at a time, and **only once every game of the round before has a confirmed result** (or was closed).
  It counts **Swiss rounds only**: wins, earlier meetings and byes from round-robin rounds are left out; Elo is the usual
  `LeagueMembers.CurrentElo`. Ranked by Swiss wins (wins by default included), then Elo, exact ties shuffled; paired top
  down (1st v 2nd ...), avoiding a rematch whenever any pairing does, else allowing the fewest. The first Swiss round is
  therefore paired by Elo. With an odd number, the lowest-ranked player among those with the fewest Swiss byes sits out
  (a game closed as not played isn't a bye; one cancelled because a player left is).
  Closing a round: from the round before the first Swiss round on (never in a league that is round robin throughout),
  games still open at the round's deadline close by themselves: an entered result is confirmed as entered
  (`MatchConfirmed`, "confirmed automatically at the end of the round"); a game nobody entered is cancelled as not
  played (`Status = Cancelled`, `Notes` "Not played by the end of the round.", no league points, no Elo; both players
  get a `MatchNotPlayed` notice). Disputed games stay open, and hold up the next Swiss round until a manager settles them
  on the Disputes tab (`POST …/disputes/{matchId}`). A manager can record a no-show before then (`POST …/matches/{id}/no-show`).
  Leagues set up with SQL need their later rounds in `PhaseRounds` first.
- **Before photo first:** when a phase is active, every player without a before photo gets a
  `BeforePhotoRequested` action in the bell (`Services/BeforePhotoRequests.cs`; checked when the API starts and
  every 15 minutes, and within a minute when the league schedule starts a phase; a phase a manager starts by hand is
  picked up within 15 minutes). It clears as soon as the before photo is
  uploaded or the player chooses Ignore, and requests for a finished phase clear by themselves. An after photo without a before photo is refused
  by the API (409) and by the database. Each player is asked once per phase.

## Database
- The Identity tables (`AspNetUsers` …) come from `Database/Tables/Identity.sql`, which `00_run_all.sql` runs first.
- The schema comes from the SQL scripts in `Database` (see `Database/README.md`). EF Core only maps the existing tables and views,
  so there are **no EF migrations**. Don't call `EnsureCreated()` or `Migrate()`. To change the schema, follow
  "Schema version and changes" in `Database/README.md` (scripts, a migration, `LeagueDbContext.DatabaseVersion`), then
  update the matching entity in `Data/Entities` and its configuration in `Data/Configurations`.
- At startup the API checks the database's schema version (`PRAGMA user_version`) against
  `LeagueDbContext.DatabaseVersion` and stops with a message saying what to run when they differ.
- Connection string: `ConnectionStrings:League` in `appsettings.json`. A relative path is resolved from the
  project folder, so the default points at `Database/league.db`. On the home server, put an absolute
  path in `appsettings.Production.json` (or the `ConnectionStrings__League` environment variable).
- The API opens the file read-write but never creates it, so a missing database shows up as an error
  instead of an empty new file. Foreign keys are switched on for every connection.

## On the home server
- Put a reverse proxy (Caddy, nginx …) in front: it handles https, serves the built site (`Front/dist`) and passes
  `/api` to the API. The API reads the proxy's `X-Forwarded-For` / `X-Forwarded-Proto` headers, so rate limits count
  each visitor and https redirects work. It trusts a proxy on the same machine only; if the proxy runs elsewhere
  (another container), set `ReverseProxy:Address` to its IP in `appsettings.Production.json`.
- Outside Development the sign-in cookie is only sent over https, so signing in over plain http won't stick.

## Layout
- `Data/LeagueDbContext.cs`: the DbContext (Identity's tables, one `DbSet` per league table the API uses, plus the
  two views it reads; `vw_LeagueStandings` is built on `vw_PlayerMatchPoints`, which isn't mapped)
- `Data/Entities`: one class per table
- `Data/Enums`: status and role values, stored as text
- `Data/Views`: read-only classes for the `vw_` views
- `Data/Configurations`: one EF configuration per entity (table name, keys, relationships)
- `Data/UtcDateTimeConverter.cs`: marks all dates read from SQLite as UTC
- `Contracts`: request and response shapes shared with the Vue app
- `Auth`: invite codes, roles, first-run admin invite, rate-limit policy name
- `Domain`: game rules with no database code (Elo, league points, roster locking, links, round-robin and Swiss pairings,
  when a round starts (`RoundTiming`), notification type names (`NotificationTypes`))
- `PlayerPage`: loads a league's rows (`PlayerPageData`) and builds the Player page responses (`PlayerPageBuilder`)
- `Services`: current player, who manages a league (`LeagueManagers`, with `SiteAdmins`), match result workflow, photo
  storage, league schedule, invites (joining and invite notifications), match pairing, new-game notices when a round
  starts, deleting a league (`LeagueDeletion`), and `LeagueJobsService`, the one background job: every minute it runs
  the league schedule, before-photo requests, pairing and new-game notices, and every 15 minutes the no-show auto-confirm
- `Controllers`: API endpoints (`/api/health`, `/api/leagues`, `/api/auth`, `/api/invites`, `/api/admin`, players, matches, roster, painting, photos, notifications)

## Type notes
- Elo values are `double` (SQLite has no decimal type, and EF can't sort decimals in SQLite).
- Enums are stored as text (`HasConversion<string>()`) and sent as text in JSON.
- Errors are ProblemDetails with the message for the user in `detail` (the front end shows it); workflow results
  become one with `StepResult.ToProblem`.
- `DateOnly` is used for league and phase start/end dates, and `DateTime` (UTC) for timestamps.
