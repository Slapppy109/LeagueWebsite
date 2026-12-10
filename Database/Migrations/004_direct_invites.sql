-- Lets a manager invite a player who already has an account, straight to their bell and My leagues page:
--   Invites.InvitedPlayerId   the existing player a direct invite was sent to
--   Invites.DeclinedAt        the player chose Decline
--   Notifications.InviteId    the invite a LeagueInviteReceived / InviteAccepted / InviteDeclined notification is about
-- Run once, after 003:  sqlite3 league.db ".read Migrations/004_direct_invites.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
ALTER TABLE Invites ADD COLUMN InvitedPlayerId INTEGER NULL CONSTRAINT FK_Invites_InvitedPlayer REFERENCES Players (Id);
ALTER TABLE Invites ADD COLUMN DeclinedAt TEXT NULL;
ALTER TABLE Notifications ADD COLUMN InviteId INTEGER NULL CONSTRAINT FK_Notifications_Invites REFERENCES Invites (Id);
CREATE INDEX IF NOT EXISTS IX_Invites_InvitedPlayer ON Invites (InvitedPlayerId) WHERE InvitedPlayerId IS NOT NULL;
