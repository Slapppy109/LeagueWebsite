-- Creates the whole SQLite schema in dependency order.
-- Run from inside the Database folder (the .read paths are relative to the current directory):
--   cd Database
--   sqlite3 league.db ".read 00_run_all.sql"
-- Safe to re-run: tables and indexes use IF NOT EXISTS and views are dropped and recreated.
-- An existing league.db created with older scripts may also need the files in Migrations/ (see README.md).

PRAGMA foreign_keys = ON;

-- Sign-in (ASP.NET Identity) tables first: Players.UserId references AspNetUsers.
.read Tables/Identity.sql

.read Tables/Players.sql
.read Tables/Leagues.sql
.read Tables/LeaguePhases.sql
.read Tables/LeagueMembers.sql
.read Tables/LeagueRules.sql
.read Tables/RuleVersions.sql
.read Tables/Invites.sql
.read Tables/Matches.sql
.read Tables/PhaseRounds.sql
.read Tables/MatchArmies.sql
.read Tables/RatingHistory.sql
.read Tables/PhaseRosters.sql
.read Tables/Photos.sql
.read Tables/PaintSubmissions.sql
.read Tables/PhasePaintPoints.sql
.read Tables/PointAdjustments.sql
.read Tables/Notifications.sql
-- Optional audit log:
-- .read Tables/AuditLog.sql

.read Views/vPlayerMatchPoints.sql
.read Views/vLeagueStandings.sql
.read Views/vPhaseStandings.sql
.read Views/vPlayerRecord.sql

-- Seed/CreateGrowthPhases.sql is not run here: it needs a :LeagueId parameter (see the file).
