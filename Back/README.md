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
  (only `/api/health`, register, login and logout are).
- **Protection:** passwords need at least 10 characters; 5 wrong passwords lock the account for 15 minutes;
  register and login allow 10 requests per minute per IP address.

| Endpoint | Who | What |
|---|---|---|
| `POST /api/auth/register` | anyone with a code | create account, join the invite's league, sign in |
| `POST /api/auth/login` | anyone | sign in |
| `POST /api/auth/logout` | anyone | sign out |
| `GET /api/auth/me` | signed in | current user, admin flag, leagues and roles |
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
| `GET …/players/{playerId}/matches` | "Next up" game and history grouped by phase |
| `GET …/players/{playerId}/rosters` | current roster and every list used in league games (Current / Retired) |
| `GET …/players/{playerId}/painting` | before/after photos and paint points per phase |
| `GET /api/leagues/{leagueId}/matches` | Matches page: the current round (games, "play by" deadline, byes) and every earlier round, newest first; `isMe` / `isMine` mark yours |
| `PUT /api/leagues/{leagueId}/roster` | edit your roster for the active phase (plain text, or one https link) and its usual `forceDisposition` (required) |
| `POST /api/matches/{id}/result` | submit your game's score, optional battle report link, and the force disposition each army used (`myDisposition`, `opponentDisposition`; each defaults to that player's roster) |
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
- League managers get an action item when a result is disputed. It has no buttons and stays until the dispute is
  settled (there's no endpoint for settling disputes yet).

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
  (`Services/NoShowAutoConfirmService.cs` checks every 15 minutes).
- **Elo** (`Domain/EloCalculator.cs`): standard expected score, scaled by the VP margin (a 20-point win = 1×)
  and damped when the favourite wins by a lot. K comes from the phase (5 / 10 / 10 / 20). The constants are at the
  top of the file if you want to tune them.
- **Rosters** (`Domain/RosterRules.cs`): editable while the phase is active, before your first game, and after a loss,
  a draw or a game you missed. A win locks it until your next game. Not while a result is waiting for confirmation,
  and not if a manager locked it.
- **Photos:** JPEG, PNG or WebP (checked by the file's first bytes), up to 10 MB, stored in `Photos:Path`
  (default `App_Data/photos`, git-ignored). No uploads once paint points are awarded.
- **Before photo first:** when a phase is active, every player without a before photo gets a
  `BeforePhotoRequested` action in the bell (`Services/BeforePhotoRequests.cs`; checked when the API starts and
  every 15 minutes, so a newly started phase is picked up within 15 minutes). It clears as soon as the before photo is
  uploaded or the player chooses Ignore, and requests for a finished phase clear by themselves. An after photo without a before photo is refused
  by the API (409) and by the database. Each player is asked once per phase.

## Database
- The Identity tables (`AspNetUsers` …) come from `Database/Tables/Identity.sql`, which `00_run_all.sql` runs first.
- The schema comes from the SQL scripts in `Database` (see `Database/README.md`). EF Core only maps the existing tables and views,
  so there are **no EF migrations**. Don't call `EnsureCreated()` or `Migrate()`. To change the schema, edit
  the SQL scripts, then update the matching entity in `Data/Entities` and its configuration in `Data/Configurations`.
- Connection string: `ConnectionStrings:League` in `appsettings.json`. A relative path is resolved from the
  project folder, so the default points at `Database/league.db`. On the home server, put an absolute
  path in `appsettings.Production.json` (or the `ConnectionStrings__League` environment variable).
- The API opens the file read-write but never creates it, so a missing database shows up as an error
  instead of an empty new file. Foreign keys are switched on for every connection.

## Layout
- `Data/LeagueDbContext.cs`: the DbContext (Identity's tables, one `DbSet` per league table, plus the four views)
- `Data/Entities`: one class per table
- `Data/Enums`: status and role values, stored as text
- `Data/Views`: read-only classes for the `vw_` views
- `Data/Configurations`: one EF configuration per entity (table name, keys, relationships)
- `Data/UtcDateTimeConverter.cs`: marks all dates read from SQLite as UTC
- `Contracts`: request and response shapes shared with the Vue app
- `Auth`: invite codes, roles, first-run admin invite, rate-limit policy name
- `Domain`: game rules with no database code (Elo, league points, roster locking, links)
- `PlayerPage`: loads a league's rows (`PlayerPageData`) and builds the Player page responses (`PlayerPageBuilder`)
- `Services`: current player, match result workflow, photo storage, no-show auto-confirm, invites (joining and invite notifications)
- `Controllers`: API endpoints (`/api/health`, `/api/leagues`, `/api/auth`, `/api/invites`, players, matches, roster, painting, photos)

## Type notes
- Elo values are `double` (SQLite has no decimal type, and EF can't sort decimals in SQLite).
- Enums are stored as text (`HasConversion<string>()`) and sent as text in JSON.
- `DateOnly` is used for league and phase start/end dates, and `DateTime` (UTC) for timestamps.
