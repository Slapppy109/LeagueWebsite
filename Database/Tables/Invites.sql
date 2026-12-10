-- Invites: single-use registration codes. Only the SHA-256 hash (64 hex chars) is stored, so a link can be shown only once.
-- User-id columns have no FK on purpose: the first-run invite is created by the literal 'system'.
-- Note: SQLite text comparison is case-sensitive, so always store and look up the hash in the same case (e.g. lowercase hex).
-- Two kinds of invite:
--   link invite:   a code the manager sends (text, email, Discord). Opening /register?code=... creates an account,
--                  or a signed-in player accepts it with POST /api/invites/accept.
--   direct invite: InvitedPlayerId set. Goes to an existing player's bell and My leagues page; they Join or Decline.
--                  It still has a (random, never shown) CodeHash so the column stays NOT NULL and unique.
-- Status is worked out, not stored:
--   Accepted = UsedAt set · Declined = DeclinedAt set · Revoked = RevokedAt set · Expired = ExpiresAt passed · otherwise Pending
-- "New link" revokes the old invite and points ReplacedByInviteId at the invite that replaced it.
CREATE TABLE IF NOT EXISTS Invites (
    Id                 INTEGER NOT NULL CONSTRAINT PK_Invites PRIMARY KEY AUTOINCREMENT,
    CodeHash           TEXT    NOT NULL,
    LeagueId           INTEGER NULL,      -- auto-join this league on signup
    Note               TEXT    NULL,      -- who it is for, e.g. "Dave from the Saturday group" (manager's own note)
    CreatedByUserId    TEXT    NOT NULL,
    CreatedAt          TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    ExpiresAt          TEXT    NOT NULL,
    UsedAt             TEXT    NULL,
    UsedByUserId       TEXT    NULL,
    RevokedAt          TEXT    NULL,      -- cancelled by a manager before it was used
    ReplacedByInviteId INTEGER NULL,      -- set when "New link" replaced this invite
    InvitedPlayerId    INTEGER NULL,      -- direct invite: the existing player it was sent to
    DeclinedAt         TEXT    NULL,      -- direct invite: the player chose Decline
    CONSTRAINT UQ_Invites_CodeHash UNIQUE (CodeHash),
    CONSTRAINT FK_Invites_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT FK_Invites_ReplacedBy FOREIGN KEY (ReplacedByInviteId) REFERENCES Invites (Id),
    CONSTRAINT FK_Invites_InvitedPlayer FOREIGN KEY (InvitedPlayerId) REFERENCES Players (Id),
    CONSTRAINT CK_Invites_CodeHash CHECK (length(CodeHash) = 64),
    CONSTRAINT CK_Invites_Note CHECK (Note IS NULL OR length(Note) <= 100),
    CONSTRAINT CK_Invites_OneOutcome CHECK ((UsedAt IS NOT NULL) + (RevokedAt IS NOT NULL) + (DeclinedAt IS NOT NULL) <= 1),
    CONSTRAINT CK_Invites_DirectNeedsLeague CHECK (InvitedPlayerId IS NULL OR LeagueId IS NOT NULL)
);

-- A player's waiting direct invites (My leagues banner)
CREATE INDEX IF NOT EXISTS IX_Invites_InvitedPlayer ON Invites (InvitedPlayerId) WHERE InvitedPlayerId IS NOT NULL;
