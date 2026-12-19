# Database guide (`Database/`)

← [Dev Guide home](README.md) · [Frontend](Frontend.md) · [Backend](Backend.md)

All data lives in one SQLite file, `Database/league.db`. The schema is written as plain SQL scripts in this folder,
and **those scripts are the source of truth**: the API maps the tables with EF Core but never creates or migrates
them. The step-by-step workflow is also in [Database/README.md](../Database/README.md).

## Contents
1. [Files](#files)
2. [Building a database](#building-a-database)
3. [The tables at a glance](#the-tables-at-a-glance)
4. [The Matches table](#the-matches-table)
5. [Views (standings and records)](#views-standings-and-records)
6. [Conventions](#conventions)
7. [How the API maps it](#how-the-api-maps-it)
8. [Schema version](#schema-version)
9. [Changing the schema](#changing-the-schema)
10. [Handy queries](#handy-queries)
11. [Gotchas](#gotchas)

---

## Files

| Path | What |
|---|---|
| [00_run_all.sql](../Database/00_run_all.sql) | builds everything in dependency order and sets the schema version |
| [Tables/](../Database/Tables) | one file per table (`Identity.sql` holds ASP.NET Identity's sign-in tables), with comments on every rule |
| [Views/](../Database/Views) | the SQL views behind standings and win/loss records |
| `Seed/DevTestData.sql` | sample data for testing (git-ignored: it contains the shared test password) |
| `Migrations/` | updates for an existing database, one per schema version after 1 (empty until the next change) |
| [README.md](../Database/README.md) | the workflow: build, version, change, rounds and deadlines, things to know |
| `league.db` | the database itself (git-ignored: it holds password hashes and player data) |

## Building a database

You need the `sqlite3` command-line tool (`winget install SQLite.SQLite` on Windows, then a new terminal).

```
cd Database
del league.db                                                     # if there's an old one
sqlite3 league.db ".read 00_run_all.sql" ".read Seed/DevTestData.sql"
```
Leave out the seed for an empty database: the API then prints a one-time admin invite when it first starts. The seed
builds a realistic league ("Tuesday Night Crusade" mid-season, a finished league, one starting soon), with dates
relative to the day you build it, so there's always an open round to test. Its header lists the test accounts and
what each one is set up to show.

To look at the data: `sqlite3 league.db`, then `.tables`, `.schema Matches`, `.mode box` and any `SELECT`. A GUI
like "DB Browser for SQLite" works too. Turn foreign keys on in any tool you write with (`PRAGMA foreign_keys = ON;`).

## The tables at a glance

```mermaid
erDiagram
    AspNetUsers ||--|| Players : "signs in as"
    Leagues ||--o{ LeaguePhases : has
    Leagues ||--o{ LeagueMembers : has
    Players ||--o{ LeagueMembers : "is in"
    LeaguePhases ||--o{ PhaseRounds : "has rounds"
    LeaguePhases ||--o{ Matches : has
    LeagueMembers ||--o{ Matches : "player 1 / player 2"
    Matches ||--o{ MatchArmies : "army snapshot"
    Matches ||--o{ RatingHistory : "Elo change"
    LeaguePhases ||--o{ PhaseRosters : "army lists"
    LeaguePhases ||--o{ PaintSubmissions : "before/after"
    PaintSubmissions }o--o| Photos : "photo ids"
    LeaguePhases ||--o{ PhasePaintPoints : "paint score"
    LeagueMembers ||--o{ PointAdjustments : "deductions/awards"
    Leagues ||--o{ RuleVersions : "rules v1, v2…"
    Leagues ||--o{ Invites : "invites to"
    Players ||--o{ Notifications : "bell items"
```

| Group | Table | One row is… |
|---|---|---|
| **Accounts** | `AspNetUsers`, `AspNetRoles`, … ([Identity.sql](../Database/Tables/Identity.sql)) | a sign-in (ASP.NET Identity's own tables; the `Admin` role lives here) |
| | [Players](../Database/Tables/Players.sql) | a person: display name, last sign-in; `DeletedAt` set = "Deleted player" (the row stays) |
| **Leagues** | [Leagues](../Database/Tables/Leagues.sql) | a league: status, starting Elo, no-show score (80), `UsesPhases`, `RoundLengthDays`, the pairing plan (`SwissFromPoints`, `SwissStartRound`) |
| | [LeaguePhases](../Database/Tables/LeaguePhases.sql) | a phase: number, points limit, win/draw/loss points, max paint points, Elo K, status |
| | [PhaseRounds](../Database/Tables/PhaseRounds.sql) | a round of a phase: `StartsOn` (date) and `PlayBy` (UTC deadline) |
| | [LeagueMembers](../Database/Tables/LeagueMembers.sql) | a player in a league: role (`Player`/`Manager`), `CurrentElo`, joined date |
| | [RuleVersions](../Database/Tables/RuleVersions.sql) | one published version of a league's rules (Markdown) |
| **Games** | [Matches](../Database/Tables/Matches.sql) | one game, from drawn to confirmed ([below](#the-matches-table)) |
| | [MatchArmies](../Database/Tables/MatchArmies.sql) | a copy of each player's roster when the result was entered (what they actually used) |
| | [RatingHistory](../Database/Tables/RatingHistory.sql) | one player's Elo before/after one confirmed played game (feeds the Elo chart) |
| **Armies and painting** | [PhaseRosters](../Database/Tables/PhaseRosters.sql) | a player's current list for a phase (faction, points, list text or link, Force Disposition, manager lock) |
| | [Photos](../Database/Tables/Photos.sql) | photo details; the image file is on disk, named by this GUID |
| | [PaintSubmissions](../Database/Tables/PaintSubmissions.sql) | a player's before and after photo for a phase (an after photo needs a before photo) |
| | [PhasePaintPoints](../Database/Tables/PhasePaintPoints.sql) | the paint points a manager awarded for a phase |
| **Points and messages** | [PointAdjustments](../Database/Tables/PointAdjustments.sql) | a manager's +/− league points with a public reason (never deleted; can be revoked) |
| | [Invites](../Database/Tables/Invites.sql) | an invite (link or direct); its status is worked out from the dates (used/declined/revoked/expired) |
| | [Notifications](../Database/Tables/Notifications.sql) | a bell item: type, message, `ActionRequired`, `ReadAt`, `ResolvedAt` |

## The Matches table

The busiest table; read [Tables/Matches.sql](../Database/Tables/Matches.sql) once in full. The columns that tell you
where a game is:

| Column | Meaning |
|---|---|
| `Status` | `Scheduled` (drawn, no result), `Played` (result entered), `Disputed`, `Cancelled` |
| `SubmittedAt` / `SubmittedBy` | when and by whom the result was entered |
| `ConfirmedAt` / `ConfirmedBy` / `AutoConfirmed` | set = locked and counted. `ConfirmedBy` NULL + `AutoConfirmed` 1 = confirmed by the system |
| `ResultType`, `NoShowPlayerId` | `Played`, or `NoShow` with who didn't turn up |
| `Player1VP` / `Player2VP`, `WinnerId` | the score; `WinnerId` NULL on a played game = a draw |
| `Player1LP` / `Player2LP` | league points, **frozen on the game** (editing a phase's scoring later never changes old games) |
| `DisputedBy` / `DisputedAt` / `DisputeReason` | who disputed it, when, why (kept after it's settled) |
| `PhaseId`, `RoundNumber` | which round of which phase |

So "confirmed" = `Status = 'Played' AND ConfirmedAt IS NOT NULL`. The table's checks enforce the combinations: a
confirmed game must have league points, a winner must be one of the two players, a no-show must name one of them,
both players must be members of the league, and the phase must belong to the league.

## Views (standings and records)

| View | What | Read by |
|---|---|---|
| [vw_PlayerMatchPoints](../Database/Views/vPlayerMatchPoints.sql) | one row per player per confirmed game, with their frozen league points | `vw_LeagueStandings` (keep it!) |
| [vw_LeagueStandings](../Database/Views/vLeagueStandings.sql) | per league and player: match points + paint points + adjustments, total floored at 0, `Position` (ties broken by Elo) | Players page, Manage, My leagues (`LeagueStandingRow`) |
| [vw_PlayerRecord](../Database/Views/vPlayerRecord.sql) | per phase and player: wins, losses, draws, wins by default, no-shows | records everywhere (`PlayerRecordRow`) |

Standings are always calculated, never stored, so they can't drift out of date.

## Conventions

- **Foreign keys are on** for every API connection (and in `00_run_all.sql`). SQLite leaves them off by default in
  other tools.
- **Dates and times are text in UTC**: `YYYY-MM-DD HH:MM:SS.SSS` for timestamps, `YYYY-MM-DD` for calendar dates.
  A round's `PlayBy` is 11:59 PM local on its last day, stored in UTC (e.g. New York in winter: `…04:59:00` next day).
- **Booleans** are `INTEGER` 0/1 with a check.
- **Enums are text** (`'Active'`, `'Manager'`, `'TakeAndHold'`) with a check listing the allowed values; the C# enums
  in `Data/Enums` must match.
- **Elo is `REAL`** (a C# `double`), rounded to 2 decimals by the API.
- **Composite foreign keys** prove that things belong together, e.g. `FOREIGN KEY (PhaseId, LeagueId) REFERENCES
  LeaguePhases (Id, LeagueId)` and `FOREIGN KEY (LeagueId, Player1Id) REFERENCES LeagueMembers (…)`.
- **No cascading deletes.** Deleting rows with children needs explicit steps (see
  `Back/LeagueApi/Services/LeagueDeletion.cs`).
- **Text comparison is case-sensitive**; invite code hashes are stored as lowercase hex.
- Constraint names say what they are: `PK_`, `FK_`, `UQ_` (unique), `CK_` (check), `IX_` (index), `UX_` (unique index).
- Every table file starts with a comment saying what a row is and which rules live in the API instead.

## How the API maps it

- [Back/LeagueApi/Data/LeagueDbContext.cs](../Back/LeagueApi/Data/LeagueDbContext.cs): one `DbSet` per table the API
  uses, the two views it reads, and the schema version check.
- [Data/Entities/](../Back/LeagueApi/Data/Entities): one class per table, with the same column names.
- [Data/Configurations/](../Back/LeagueApi/Data/Configurations): one EF mapping per entity (table name, keys,
  relationships, enums stored as strings). Picked up automatically (`ApplyConfigurationsFromAssembly`), so **any**
  configuration class in that folder is active.
- [Data/Views/](../Back/LeagueApi/Data/Views) + `ViewConfigurations.cs`: the views as keyless read-only rows.
- [Data/UtcDateTimeConverter.cs](../Back/LeagueApi/Data/UtcDateTimeConverter.cs): every `DateTime` read back is UTC.
- A few places use raw SQL on purpose (league and account deletion). They're the ones to update when tables change.

## Schema version

The database records its schema version in SQLite's built-in `PRAGMA user_version`
(`sqlite3 league.db "PRAGMA user_version"`). `00_run_all.sql` ends by setting it, and the API checks it at startup
against `LeagueDbContext.DatabaseVersion`. If they differ, the API stops with a message that says what to do: run
the migrations above your version, or update the API. Version 1 is the schema of 2026-12-18.

## Changing the schema

Every schema change touches the same places. Do them all in one change:

1. **Tables/ or Views/**: edit the script, so a brand-new database gets the change. Add a comment for any rule.
2. **Migrations/NNN_what_it_does.sql**: the same change for an existing database, numbered with the new version
   (`002_…` for version 2), ending with `PRAGMA user_version = NNN;`. SQLite's `ALTER TABLE` can add a column but
   not a check constraint; say so in the comment if that matters.
3. **Raise the version** at the end of `00_run_all.sql` and in `LeagueDbContext.DatabaseVersion`.
4. **The API mapping**: the entity in `Data/Entities`, its configuration in `Data/Configurations`, and a new `DbSet`
   for a new table.
5. **Deletes**: a new table that points at a league (directly or through phases, matches or invites) needs a step
   in `LeagueDeletion.Steps`. `LeagueDeletionTests` fails until it has one. If it holds a player's own data, look at
   `AdminController.DeletePlayer` too.
6. **Sample data**: update `Seed/DevTestData.sql` if the new column is required or worth showing.
7. Run `dotnet test` in `Back` (the tests build the schema from your scripts), then rebuild your own `league.db`
   or run your migration on it, and try it in the browser.

## Handy queries

Read-only queries for when you're debugging (`sqlite3 league.db`, then `.mode box`):

```sql
-- Leagues and their state
SELECT Id, Name, Status, UsesPhases, RoundLengthDays, SwissFromPoints FROM Leagues;

-- The rounds of league 1 with their deadlines
SELECT p.PhaseNumber, r.RoundNumber, r.StartsOn, r.PlayBy
FROM PhaseRounds r JOIN LeaguePhases p ON p.Id = r.PhaseId
WHERE p.LeagueId = 1 ORDER BY p.PhaseNumber, r.RoundNumber;

-- Games still waiting for something in league 1
SELECT Id, PhaseId, RoundNumber, Player1Id, Player2Id, Status, SubmittedAt, ConfirmedAt
FROM Matches WHERE LeagueId = 1 AND ConfirmedAt IS NULL AND Status <> 'Cancelled';

-- Standings
SELECT Position, DisplayName, TotalPoints, MatchPoints, PaintPoints, AdjustmentPoints, round(CurrentElo, 1)
FROM vw_LeagueStandings WHERE LeagueId = 1 ORDER BY Position;

-- A player's open bell items
SELECT Type, ActionRequired, Message, CreatedAt FROM Notifications
WHERE RecipientPlayerId = 1 AND ResolvedAt IS NULL AND ReadAt IS NULL ORDER BY CreatedAt DESC;

-- Elo history of one player in league 1
SELECT MatchId, RatingBefore, RatingAfter, Delta, KFactorUsed, CreatedAt
FROM RatingHistory WHERE LeagueId = 1 AND PlayerId = 1 ORDER BY CreatedAt;
```

## Gotchas

- **Don't add games with SQL.** Pairing is automatic and only fills the rounds after the last round that already has
  a game, so a game typed into a later round stops the rounds before it from ever being paired. SQL is only for
  adding rounds to a league set up by hand, or moving a deadline (`PhaseRounds`), see
  [Database/README.md](../Database/README.md).
- **Don't edit `league.db` while the API is running.** Stop the API first, or you may hit "database is locked".
- **Re-running `00_run_all.sql` on an old database doesn't upgrade it**: tables use `IF NOT EXISTS`, so changed
  tables stay as they were. Use a migration.
- **Back up `league.db`** before anything risky on the real server: it's the only copy of the league. Copying the
  file while the API is stopped is enough.
- **Never commit `league.db` or `Seed/DevTestData.sql`** (`.gitignore` in this folder already excludes them).
