# Warhammer league: database (SQLite)

The schema for `league.db`, the SQLite database the API reads and writes. These scripts are the source of truth for the
schema: the API does not use EF Core migrations.

## Create the database
```
cd Database
sqlite3 league.db ".read 00_run_all.sql"
```
These commands need the `sqlite3` command-line tool. On Windows: `winget install SQLite.SQLite`, then open a new
terminal (or download the "command-line tools" bundle from sqlite.org and put `sqlite3.exe` on your PATH).

This creates the sign-in tables, the league tables and the views, and sets the schema version (below). It can be re-run
safely (tables and indexes use `IF NOT EXISTS`, views are dropped and recreated). The API expects the file at
`Database/league.db` (see `ConnectionStrings:League` in `Back/LeagueApi/appsettings.json`).

Leagues are made on the Admin page (**Create league**), which adds every phase and round with its dates.

For a test database add the sample data (git-ignored, see `.gitignore`): delete `league.db` first, then
`sqlite3 league.db ".read 00_run_all.sql" ".read Seed/DevTestData.sql"`.

## Schema version and changes
The database records its schema version in SQLite's `PRAGMA user_version` (see it with
`sqlite3 league.db "PRAGMA user_version"`). The API checks it when it starts and stops with a message saying what to
run if it isn't the version it needs (`LeagueDbContext.DatabaseVersion`). Version 1 is the schema of 2026-12-18.

To change the schema:
1. Change the files in `Tables/` or `Views/`, so a new database gets the change.
2. Add `Migrations/NNN_what_it_does.sql`, numbered with the new version (002 for version 2), that makes the same change
   to an existing database and ends with `PRAGMA user_version = NNN;`.
3. Raise the version at the end of `00_run_all.sql` and in `LeagueDbContext.DatabaseVersion`.

To update an existing database, run the migrations above its version, in order, from the Database folder, e.g.
`sqlite3 league.db ".read Migrations/002_what_it_does.sql"`.

A database built before versions were recorded reads as version 0. One built from the scripts of 2026-12-17 or later
has the version 1 schema: mark it with `sqlite3 league.db "PRAGMA user_version = 1"` (it may still hold the old, empty
`LeagueRules` table and `vw_PhaseStandings` view, which nothing uses). An older one: rebuild it.

## Layout
- `00_run_all.sql`: creates everything in dependency order and sets the schema version
- `Tables/`: one file per table. `Identity.sql` holds the ASP.NET Identity sign-in tables (`AspNetUsers`, `AspNetRoles` …)
- `Views/`: league standings, points per match (which the standings are built on), player records
- `Seed/DevTestData.sql`: sample data for testing (git-ignored)
- `Migrations/`: updates for existing databases, one per schema version after 1

## Rounds and deadlines
Each game belongs to a round of its phase (`Matches.RoundNumber`), and each round has a start date and a "play by"
deadline in `PhaseRounds`. Create league makes every round with its dates, and the API pairs the games by itself
(round robin, then Swiss; see `Back/README.md`). **Don't add games with SQL**: pairing only fills the rounds after the
last round that has a game, so a game typed into a later round stops the rounds before it from ever being paired.

SQL is only needed to add rounds to a league set up by hand, or to move a deadline (there's no screen for either yet),
e.g. round 5 of phase 2:
```
INSERT INTO PhaseRounds (PhaseId, RoundNumber, StartsOn, PlayBy) VALUES (2, 5, '2026-12-16', '2026-12-22 04:59:00');
UPDATE PhaseRounds SET PlayBy = '2026-12-29 04:59:00' WHERE PhaseId = 2 AND RoundNumber = 5;
```
`PlayBy` is UTC: 11:59 PM on Dec 21 in New York (UTC−5) is `2026-12-22 04:59:00`. Anyone in the league with no game
that round is shown as having a bye.

## Things to know
- **Foreign keys are off by default in SQLite.** `00_run_all.sql` turns them on for its session and the API turns them on
  for every connection. Any other tool you use to edit data needs `PRAGMA foreign_keys = ON;`.
- **Dates** are stored as text in UTC: `YYYY-MM-DD HH:MM:SS.SSS` for timestamps, `YYYY-MM-DD` for dates.
- **Elo values are `REAL`** (a `double` in C#). SQLite has no decimal type, and EF can't sort decimals in SQLite.
- **Text lengths aren't enforced** by SQLite, so the API validates them.
- **Text comparison is case-sensitive.** Invite code hashes are stored as lowercase hex.
- **`league.db` holds password hashes**, so it is git-ignored (see `.gitignore` here). Back it up, but don't commit it.
- **A new table needs its deletes.** There are no cascading deletes, so a table that points at a league (directly or
  through its phases, matches or invites) needs a step in `Back/LeagueApi/Services/LeagueDeletion.cs` (the test
  `LeagueDeletionTests` fails until it has one). If it holds a player's own data, also look at
  `AdminController.DeletePlayer`.
- **Painting starts with a before photo.** The database refuses an after photo without a before photo
  (`PaintSubmissions`), and allows one open before-photo request per player per phase (`Notifications`).
- Rules that live in the API rather than the database: when a roster can be edited, Elo calculation and replay,
  the 48-hour auto-confirm for no-shows, the paint-points cap, and who may edit a roster or upload photos
  (only the player, on their own page).
