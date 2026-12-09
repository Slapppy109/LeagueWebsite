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
    CreatedBy         INTEGER NULL,
    CreatedAt         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT FK_Leagues_CreatedBy FOREIGN KEY (CreatedBy) REFERENCES Players (Id),
    CONSTRAINT CK_Leagues_Status CHECK (Status IN ('Draft', 'Active', 'Finished')),
    CONSTRAINT CK_Leagues_Dates CHECK (EndDate IS NULL OR StartDate IS NULL OR EndDate >= StartDate),
    CONSTRAINT CK_Leagues_NoShowScore CHECK (NoShowWinnerScore >= 0)
);
