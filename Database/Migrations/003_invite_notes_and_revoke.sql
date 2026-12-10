-- Adds what the Invites page needs to a league.db created before it existed:
--   Note               who the invite is for (up to 100 characters)
--   RevokedAt          a revoked invite now shows as "Revoked", not "Expired"
--   ReplacedByInviteId "New link" cancels the old invite and points it at the new one
-- Invites that were revoked the old way (ExpiresAt moved to the moment of revoking) stay "Expired".
-- Run once:  sqlite3 league.db ".read Migrations/003_invite_notes_and_revoke.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
ALTER TABLE Invites ADD COLUMN Note TEXT NULL CONSTRAINT CK_Invites_Note CHECK (Note IS NULL OR length(Note) <= 100);
ALTER TABLE Invites ADD COLUMN RevokedAt TEXT NULL;
ALTER TABLE Invites ADD COLUMN ReplacedByInviteId INTEGER NULL CONSTRAINT FK_Invites_ReplacedBy REFERENCES Invites (Id);
