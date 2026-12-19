# Warhammer league: database (SQLite)

The schema for `league.db`, the SQLite database the API reads and writes. These scripts are the source of truth for the
schema: the API does not use EF Core migrations.

## Create the database
```
cd Database
sqlite3 league.db ".read 00_run_all.sql"
```
This creates the sign-in tables, the league tables and the views. It can be re-run safely (tables and indexes use
`IF NOT EXISTS`, views are dropped and recreated). The API expects the file at `Database/league.db`
(see `ConnectionStrings:League` in `Back/LeagueApi/appsettings.json`).

Then, for each new growth league, create its four phases:
```
sqlite3 league.db
.parameter set :LeagueId 1
.read Seed/CreateGrowthPhases.sql
```
Running it twice for the same league fails on the unique (LeagueId, PhaseNumber) constraint, so phases can't be duplicated.

## Updating an existing database
When a table changes after `league.db` was created, a script in `Migrations/` brings an existing database up to date.
Run each one you haven't run yet, in number order, from the Database folder:
```
sqlite3 league.db ".read Migrations/001_drop_Matches_ScheduledAt.sql"
sqlite3 league.db ".read Migrations/002_before_photo_requests.sql"
sqlite3 league.db ".read Migrations/003_invite_notes_and_revoke.sql"
sqlite3 league.db ".read Migrations/004_direct_invites.sql"
sqlite3 league.db ".read Migrations/005_force_disposition.sql"
sqlite3 league.db ".read Migrations/006_match_rounds.sql"
sqlite3 league.db ".read Migrations/007_admin_accounts.sql"
sqlite3 league.db ".read Migrations/008_league_schedule.sql"
sqlite3 league.db ".read Migrations/009_rule_versions.sql"
sqlite3 league.db ".read Migrations/010_pairing_plan.sql"
sqlite3 league.db ".read Migrations/011_match_disputes.sql"
```
A database created from the current scripts already has every change and needs none of them.

| Migration | What it does |
|---|---|
| `001_drop_Matches_ScheduledAt.sql` | Removes `Matches.ScheduledAt` (match scheduling is handled off-site) |
| `002_before_photo_requests.sql` | One open "upload your before photo" request per player per phase |
| `003_invite_notes_and_revoke.sql` | Invites get a "who is it for" note, a Revoked state, and a link to the invite that replaced them. Run it only once |
| `004_direct_invites.sql` | Invites sent straight to an existing player (`InvitedPlayerId`), a Declined state, and `Notifications.InviteId`. Run it only once |
| `005_force_disposition.sql` | Each roster's usual Force Disposition and the one each army used in a match (`PhaseRosters` / `MatchArmies.ForceDisposition`). Run it only once |
| `006_match_rounds.sql` | Rounds for the Matches page: `Matches.RoundNumber` (existing games are numbered in the order they were played, nobody twice in a round) and the `PhaseRounds` table with each round's start date and "play by" deadline. Run it only once |
| `007_admin_accounts.sql` | For the Admin page: `Players.LastSignInAt` (shown in the accounts list) and `Players.DeletedAt` (a deleted account's row stays as "Deleted player" so past games, standings and Elo don't change). Run it only once |
| `008_league_schedule.sql` | For the Create league form: `Leagues.UsesPhases` (0 = a league of rounds only; it still has one phase, which pages hide) and `Leagues.RoundLengthDays`. Run it only once |
| `009_rule_versions.sql` | For the Manage page: `RuleVersions`, a league's rules as Markdown, one row per imported version. Safe to re-run |
| `010_pairing_plan.sql` | Pairing plan: `Leagues.SwissFromPoints` (round robin until the first phase at this points limit, then Swiss; default 2000) and `Leagues.SwissStartRound` (a manager's change: Swiss from this league round). Run it only once |
| `011_match_disputes.sql` | For the Disputes tab: `Matches.DisputedBy`, `DisputedAt` and `DisputeReason` (who disputed a result, when and why). Run it only once |

## Layout
- `00_run_all.sql`: creates everything in dependency order
- `Tables/`: one file per table. `Identity.sql` holds the ASP.NET Identity sign-in tables (`AspNetUsers`, `AspNetRoles` …)
- `Views/`: standings, phase standings, points per match, player records
- `Seed/CreateGrowthPhases.sql`: the four growth phases for a league
- `Migrations/`: one-off updates for databases created with older scripts

## Rounds and deadlines
Each game belongs to a round of its phase (`Matches.RoundNumber`). The Matches page shows the earliest round of the
active phase that still has a game without a confirmed result as the **current round**; every earlier round is history.
A league made with the Admin page's **Create league** form gets every round's dates when it's created (see
`Back/README.md`, Creating a league). There's no screen for pairing games yet, so add the games with SQL, and for older
leagues the round's dates too, e.g. round 5 of phase 2:
```
INSERT INTO PhaseRounds (PhaseId, RoundNumber, StartsOn, PlayBy) VALUES (2, 5, '2026-12-16', '2026-12-22 04:59:00');
INSERT INTO Matches (LeagueId, PhaseId, RoundNumber, Player1Id, Player2Id) VALUES (1, 2, 5, 3, 7), (1, 2, 5, 4, 9);
```
`PlayBy` is UTC: 11:59 PM on Dec 21 in New York (UTC−5) is `2026-12-22 04:59:00`. Anyone in the league with no game
that round is shown as having a bye. A round with no `PhaseRounds` row still works; it just shows no deadline.

## Things to know
- **Foreign keys are off by default in SQLite.** `00_run_all.sql` turns them on for its session and the API turns them on
  for every connection. Any other tool you use to edit data needs `PRAGMA foreign_keys = ON;`.
- **Dates** are stored as text in UTC: `YYYY-MM-DD HH:MM:SS.SSS` for timestamps, `YYYY-MM-DD` for dates.
- **Elo values are `REAL`** (a `double` in C#). SQLite has no decimal type, and EF can't sort decimals in SQLite.
- **Text lengths aren't enforced** by SQLite, so the API validates them.
- **Text comparison is case-sensitive.** Invite code hashes are stored as lowercase hex.
- **`league.db` holds password hashes**, so it is git-ignored (see `.gitignore` here). Back it up, but don't commit it.
- `AuditLog` is optional (commented out in `00_run_all.sql`), and the API doesn't use it. Neither does it read
  `LeagueRules` (replaced by `RuleVersions`), `vw_PlayerMatchPoints` or `vw_PhaseStandings`.
- **A new table needs its deletes.** There are no cascading deletes, so a table that points at a league (directly or
  through its phases, matches or invites) needs a step in `Back/LeagueApi/Services/LeagueDeletion.cs` (the test
  `LeagueDeletionTests` fails until it has one). If it holds a player's own data, also look at
  `AdminController.DeletePlayer`.
- **Painting starts with a before photo.** The database refuses an after photo without a before photo
  (`PaintSubmissions`), and allows one open before-photo request per player per phase (`Notifications`).
- Rules that live in the API rather than the database: when a roster can be edited, Elo calculation and replay,
  the 48-hour auto-confirm for no-shows, the paint-points cap, and who may edit a roster or upload photos
  (only the player, on their own page).
