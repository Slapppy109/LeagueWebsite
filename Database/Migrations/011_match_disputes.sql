-- Disputes tab on the Manage page: who disputed a result, when and why (before this, only the bell message had it).
--   Matches.DisputedBy     the player who disputed it
--   Matches.DisputedAt     when (UTC)
--   Matches.DisputeReason  their reason, up to 500 characters (the API trims it)
-- Disputes made before this migration show without a date or reason. A settled dispute keeps these, so it's clear
-- afterwards that the result was disputed.
-- Run once, from the Database folder, after 010:  sqlite3 league.db ".read Migrations/011_match_disputes.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
ALTER TABLE Matches ADD COLUMN DisputedBy INTEGER NULL REFERENCES Players (Id);
ALTER TABLE Matches ADD COLUMN DisputedAt TEXT NULL;
ALTER TABLE Matches ADD COLUMN DisputeReason TEXT NULL;
