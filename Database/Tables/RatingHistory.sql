-- RatingHistory: one row per player per confirmed, played match. No rows for no-show matches (Elo ignores them).
-- Lets you chart Elo over time and replay from scratch if a result is overridden or the formula changes.
-- Elo values are REAL (double in C#); round to 2 decimals in the API before saving.
CREATE TABLE IF NOT EXISTS RatingHistory (
    Id           INTEGER NOT NULL CONSTRAINT PK_RatingHistory PRIMARY KEY AUTOINCREMENT,
    LeagueId     INTEGER NOT NULL,
    PhaseId      INTEGER NOT NULL,
    PlayerId     INTEGER NOT NULL,
    MatchId      INTEGER NOT NULL,
    RatingBefore REAL    NOT NULL,
    RatingAfter  REAL    NOT NULL,
    Delta        REAL    NOT NULL,
    KFactorUsed  REAL    NULL,
    CreatedAt    TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT UQ_RatingHistory_Match_Player UNIQUE (MatchId, PlayerId),
    CONSTRAINT FK_RatingHistory_Phase_League FOREIGN KEY (PhaseId, LeagueId) REFERENCES LeaguePhases (Id, LeagueId),
    CONSTRAINT FK_RatingHistory_Member FOREIGN KEY (LeagueId, PlayerId) REFERENCES LeagueMembers (LeagueId, PlayerId),
    CONSTRAINT FK_RatingHistory_Matches FOREIGN KEY (MatchId) REFERENCES Matches (Id)
);

CREATE INDEX IF NOT EXISTS IX_RatingHistory_League_Player ON RatingHistory (LeagueId, PlayerId, CreatedAt);
