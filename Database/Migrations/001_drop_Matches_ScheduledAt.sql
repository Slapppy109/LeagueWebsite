-- Removes Matches.ScheduledAt from a league.db created before the column was dropped.
-- Match scheduling is handled off-site, so the column is no longer used.
-- Run once:  sqlite3 league.db ".read Migrations/001_drop_Matches_ScheduledAt.sql"
-- (SQLite 3.35 or newer. Safe because no index, constraint or view uses this column.)
ALTER TABLE Matches DROP COLUMN ScheduledAt;
