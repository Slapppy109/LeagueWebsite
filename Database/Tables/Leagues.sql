-- Leagues: top-level container. Elo K-factor lives on LeaguePhases, not here.
CREATE TABLE IF NOT EXISTS Leagues (
    Id                INTEGER NOT NULL CONSTRAINT PK_Leagues PRIMARY KEY AUTOINCREMENT,
    Name              TEXT    NOT NULL,
    Description       TEXT    NULL,
    GameSystem        TEXT    NOT NULL DEFAULT 'Warhammer 40,000',
    Status            TEXT    NOT NULL DEFAULT 'Draft',
    StartDate         TEXT    NULL,     -- 'YYYY-MM-DD'
    EndDate           TEXT    NULL,     -- 'YYYY-MM-DD'
    StartingElo       REAL    NOT NULL DEFAULT 1500,
    NoShowWinnerScore INTEGER NOT NULL DEFAULT 80,  -- VP awarded to the present player (absent player gets 0)
    UsesPhases        INTEGER NOT NULL DEFAULT 1,   -- 0: a league of rounds only (it still has one phase, which pages don't show)
    RoundLengthDays   INTEGER NULL,                 -- days in each round, as set when the league was created
    SwissFromPoints   INTEGER NOT NULL DEFAULT 2000, -- pairings: round robin until the first phase at this points limit, then Swiss
    SwissStartRound   INTEGER NULL,                 -- a manager's change: Swiss from this round of the league (NULL: from SwissFromPoints)
    CreatedBy         INTEGER NULL,
    CreatedAt         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT FK_Leagues_CreatedBy FOREIGN KEY (CreatedBy) REFERENCES Players (Id),
    CONSTRAINT CK_Leagues_Status CHECK (Status IN ('Draft', 'Active', 'Finished')),
    CONSTRAINT CK_Leagues_Dates CHECK (EndDate IS NULL OR StartDate IS NULL OR EndDate >= StartDate),
    CONSTRAINT CK_Leagues_NoShowScore CHECK (NoShowWinnerScore >= 0),
    CONSTRAINT CK_Leagues_UsesPhases CHECK (UsesPhases IN (0, 1)),
    CONSTRAINT CK_Leagues_RoundLength CHECK (RoundLengthDays IS NULL OR RoundLengthDays >= 1),
    CONSTRAINT CK_Leagues_SwissFrom CHECK (SwissFromPoints BETWEEN 500 AND 3000),
    CONSTRAINT CK_Leagues_SwissStart CHECK (SwissStartRound IS NULL OR SwissStartRound >= 1)
);
