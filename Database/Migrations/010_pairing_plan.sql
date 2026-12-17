-- Pairing plan: round robin for the early phases, then Swiss.
--   Leagues.SwissFromPoints  round robin until the first phase whose points limit is at least this, then Swiss to
--                            the end (2000 by default, set on the Create league form). A league without phases is
--                            Swiss every round.
--   Leagues.SwissStartRound  a manager's change on the Manage page: Swiss from this round of the league, counted
--                            through every phase (NULL: from SwissFromPoints).
-- Run once, from the Database folder, after 009:  sqlite3 league.db ".read Migrations/010_pairing_plan.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
-- (ALTER TABLE can't add a CHECK constraint in SQLite; a fresh database from Tables/Leagues.sql has them, and the
--  API validates both values.)
ALTER TABLE Leagues ADD COLUMN SwissFromPoints INTEGER NOT NULL DEFAULT 2000;
ALTER TABLE Leagues ADD COLUMN SwissStartRound INTEGER NULL;
