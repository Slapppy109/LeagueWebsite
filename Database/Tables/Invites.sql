-- Invites: single-use registration codes. Only the SHA-256 hash (64 hex chars) is stored.
-- User-id columns have no FK on purpose: the first-run invite is created by the literal 'system'.
-- Note: SQLite text comparison is case-sensitive, so always store and look up the hash in the same case (e.g. lowercase hex).
CREATE TABLE IF NOT EXISTS Invites (
    Id              INTEGER NOT NULL CONSTRAINT PK_Invites PRIMARY KEY AUTOINCREMENT,
    CodeHash        TEXT    NOT NULL,
    LeagueId        INTEGER NULL,      -- auto-join this league on signup
    CreatedByUserId TEXT    NOT NULL,
    CreatedAt       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    ExpiresAt       TEXT    NOT NULL,
    UsedAt          TEXT    NULL,
    UsedByUserId    TEXT    NULL,
    CONSTRAINT UQ_Invites_CodeHash UNIQUE (CodeHash),
    CONSTRAINT FK_Invites_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT CK_Invites_CodeHash CHECK (length(CodeHash) = 64)
);
