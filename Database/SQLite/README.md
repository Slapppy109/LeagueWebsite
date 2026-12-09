# Warhammer league: SQLite scripts

SQLite version of the SQL Server scripts in the parent `Database` folder. Same tables, columns, constraints, indexes and views.

## Running
```
cd Database\SQLite
sqlite3 league.db ".read 00_run_all.sql"
```
Then, for each new growth league:
```
sqlite3 league.db
.parameter set :LeagueId 1
.read Seed/CreateGrowthPhases.sql
```
The scripts can be re-run safely (tables and indexes use `IF NOT EXISTS`, views are dropped and recreated).

## What changed from the SQL Server version
| SQL Server | SQLite |
|---|---|
| `dbo.` prefix | removed (SQLite has no schemas) |
| `INT IDENTITY(1,1)` | `INTEGER PRIMARY KEY AUTOINCREMENT` |
| `NVARCHAR(n)` / `NVARCHAR(MAX)` | `TEXT` (lengths are not enforced; validate them in the API / EF) |
| `DATETIME2`, `DATE` | `TEXT` (`YYYY-MM-DD HH:MM:SS.SSS` in UTC; dates as `YYYY-MM-DD`) |
| `SYSUTCDATETIME()` | `strftime('%Y-%m-%d %H:%M:%f', 'now')` (UTC, millisecond precision) |
| `BIT` | `INTEGER` with a `CHECK (x IN (0, 1))` |
| `DECIMAL(8,2)` (Elo, K-factor) | `REAL`: map to `double` in C#, and round Elo to 2 decimals before saving |
| `UNIQUEIDENTIFIER` + `NEWID()` | `TEXT`; the API generates the GUID (`Guid.NewGuid()`) |
| `N'...'` strings | plain `'...'` |
| `INCLUDE (...)` on indexes | removed; on two indexes the included columns became key columns |
| `CROSS APPLY (VALUES ...)` in views | `UNION ALL` |
| `ISNULL` / `CASE WHEN x < 0` | `IFNULL` / `MAX(x, 0)` |
| `CREATE OR ALTER VIEW` | `DROP VIEW IF EXISTS` + `CREATE VIEW` |
| `usp_CreateGrowthPhases` stored procedure | `Seed/CreateGrowthPhases.sql` with a `:LeagueId` parameter. Running it twice for one league fails on the unique (LeagueId, PhaseNumber) constraint, which replaces the procedure's error |
| `LIKE N'https://%'` URL checks | `substr(url, 1, 8) = 'https://'` (SQLite `LIKE` ignores case) |
| `GO`, `:r` (sqlcmd) | `.read` (sqlite3 command line) |

## Things to know
- **Foreign keys are off by default in SQLite.** `00_run_all.sql` turns them on for that session, and EF Core's SQLite provider turns them on for every connection. Any other tool you use to edit data needs `PRAGMA foreign_keys = ON;`.
- **Decimal → double.** EF Core's SQLite provider can't sort or compare `decimal` columns inside the database, which would break ordering the leaderboard by Elo. That's why the Elo columns are `REAL`.
- **Text comparisons are case-sensitive** (SQL Server's default is not). Store `Invites.CodeHash` in one case, e.g. lowercase hex, and compare user-entered names with `COLLATE NOCASE` or by normalising in the API.
- `Tables/Identity.sql` creates the ASP.NET Identity tables (`AspNetUsers`, `AspNetRoles` …) used for sign-in. It runs first, because `Players.UserId` references `AspNetUsers`. The API does not use EF migrations, so this script replaces the Identity migration.
- `AuditLog` is still optional (commented out in `00_run_all.sql`).
- All the "Rules that stay in the API" in the parent README still apply unchanged.
