-- Creates the whole SQLite schema in dependency order.
-- Run from inside this folder (the .read paths are relative to the current directory):
--   cd Database\SQLite
--   sqlite3 league.db ".read 00_run_all.sql"
-- Prerequisite: ASP.NET Identity's tables (AspNetUsers etc.) should exist, because Players references AspNetUsers.
-- Safe to re-run: tables and indexes use IF NOT EXISTS and views are dropped and recreated.

PRAGMA foreign_keys = ON;

.read Tables/Players.sql
.read Tables/Leagues.sql
.read Tables/LeaguePhases.sql
.read Tables/LeagueMembers.sql
.read Tables/LeagueRules.sql
.read Tables/Invites.sql
.read Tables/Matches.sql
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
