-- Create league form: leagues without phases, and the length of a round.
--   Leagues.UsesPhases       1 (default): a growth league with phases. 0: a league of rounds only. It still gets one
--                            phase (matches, standings, rosters and paint points all belong to a phase); pages hide it.
--   Leagues.RoundLengthDays  days in each round, as set when the league was created (NULL for older leagues)
-- Run once, from the Database folder, after 007:  sqlite3 league.db ".read Migrations/008_league_schedule.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
-- (ALTER TABLE can't add a CHECK constraint in SQLite; a fresh database from Tables/Leagues.sql has them, and the
--  API validates both values.)
ALTER TABLE Leagues ADD COLUMN UsesPhases INTEGER NOT NULL DEFAULT 1;
ALTER TABLE Leagues ADD COLUMN RoundLengthDays INTEGER NULL;
