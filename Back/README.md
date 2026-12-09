# LeagueApi

ASP.NET Core Web API (.NET 10) for the league site, using EF Core with SQLite.

## Run it
1. Create the database once (from the repo root):
   ```
   cd Database\SQLite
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
| `POST /api/invites` | admin / manager | create an invite (returns the code once) |
| `GET /api/invites` | admin / manager | recent invites you can see, with status |
| `DELETE /api/invites/{id}` | admin / manager | revoke an unused invite |

## Database
- The Identity tables (`AspNetUsers` …) come from `Database/SQLite/Tables/Identity.sql`, which `00_run_all.sql` runs first.
- The schema comes from the SQL scripts in `Database/SQLite`. EF Core only maps the existing tables and views,
  so there are **no EF migrations**. Don't call `EnsureCreated()` or `Migrate()`. To change the schema, edit
  the SQL scripts, then update the matching entity in `Data/Entities` and its configuration in `Data/Configurations`.
- Connection string: `ConnectionStrings:League` in `appsettings.json`. A relative path is resolved from the
  project folder, so the default points at `Database/SQLite/league.db`. On the home server, put an absolute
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
- `Contracts`: response shapes sent to the Vue app
- `Auth`: invite codes, roles, first-run admin invite, rate-limit policy name
- `Controllers`: API endpoints (`/api/health`, `/api/leagues`, `/api/auth`, `/api/invites`)

## Type notes
- Elo values are `double` (SQLite has no decimal type, and EF can't sort decimals in SQLite).
- Enums are stored as text (`HasConversion<string>()`) and sent as text in JSON.
- `DateOnly` is used for league and phase start/end dates, and `DateTime` (UTC) for timestamps.
