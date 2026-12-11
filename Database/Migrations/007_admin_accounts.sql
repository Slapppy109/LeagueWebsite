-- Admin page: when each player last signed in, and accounts an admin has deleted.
--   Players.LastSignInAt  UTC time of the last sign-in (NULL until they next sign in)
--   Players.DeletedAt     set when an admin deletes the account. The row is kept and renamed 'Deleted player' so
--                         past games, standings and Elo stay as they are; the sign-in itself is scrubbed and locked.
-- Run once, from the Database folder, after 006:  sqlite3 league.db ".read Migrations/007_admin_accounts.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
ALTER TABLE Players ADD COLUMN LastSignInAt TEXT NULL;
ALTER TABLE Players ADD COLUMN DeletedAt TEXT NULL;
