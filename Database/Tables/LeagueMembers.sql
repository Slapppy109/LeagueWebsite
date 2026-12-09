-- LeagueMembers: who is in which league, their role, and their single per-league Elo (carries across phases).
-- EF Core note: map Role with HasConversion<string>() because it is stored as text. CurrentElo is a double.
CREATE TABLE IF NOT EXISTS LeagueMembers (
    LeagueId   INTEGER NOT NULL,
    PlayerId   INTEGER NOT NULL,
    Role       TEXT    NOT NULL DEFAULT 'Player',
    CurrentElo REAL    NOT NULL DEFAULT 1500,
    JoinedAt   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT PK_LeagueMembers PRIMARY KEY (LeagueId, PlayerId),
    CONSTRAINT FK_LeagueMembers_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT FK_LeagueMembers_Players FOREIGN KEY (PlayerId) REFERENCES Players (Id),
    CONSTRAINT CK_LeagueMembers_Role CHECK (Role IN ('Player', 'Manager'))
);

CREATE INDEX IF NOT EXISTS IX_LeagueMembers_Player ON LeagueMembers (PlayerId, Role);
