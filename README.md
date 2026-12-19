# LeagueWebsite

A private, self-hosted site for a Warhammer 40K growth league of 10–20 players: Elo ratings, league points, phases
(500 / 1000 / 1500 / 2000), rosters, painting points with before and after photos, and match results that the
opponent confirms. Accounts are invite-only.

**New here?** Start with the [Dev Guide](Dev%20Guide/README.md): the league's vocabulary, how the pieces fit, first-day
setup, and one guide each for the [front end](Dev%20Guide/Frontend.md), [back end](Dev%20Guide/Backend.md) and
[database](Dev%20Guide/Database.md).

| Folder | What | Start here |
|---|---|---|
| `Front` | Vue 3 + TypeScript site | `Front/README.md`; the look is described in `Front/DESIGN.md` |
| `Back` | ASP.NET Core API (.NET 10, EF Core over SQLite) | `Back/README.md` (every endpoint and the game rules) |
| `Database` | SQLite schema as SQL scripts, with a schema version the API checks | `Database/README.md` |

## Run it locally
1. Create the database once (needs the `sqlite3` tool: `winget install SQLite.SQLite`): `cd Database` then
   `sqlite3 league.db ".read 00_run_all.sql"`
2. Start the API: `cd Back\LeagueApi` then `dotnet run --launch-profile http` (http://localhost:5008). On the first run
   it prints a one-time admin invite link.
3. Start the site: `cd Front`, `npm install`, then `npm run dev` (http://localhost:5173), and open the invite link.
