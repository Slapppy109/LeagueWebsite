-- LeaguePhases: growth-league phases (500 / 1000 / 1500 / 2000). Holds the scoring rules for matches in the phase.
-- WinPoints / LossPoints / DrawPoints are league points (LP). EloKFactor is the Elo K for matches in the phase.
CREATE TABLE IF NOT EXISTS LeaguePhases (
    Id             INTEGER NOT NULL CONSTRAINT PK_LeaguePhases PRIMARY KEY AUTOINCREMENT,
    LeagueId       INTEGER NOT NULL,
    PhaseNumber    INTEGER NOT NULL,
    Name           TEXT    NOT NULL,
    PointsLimit    INTEGER NOT NULL,
    WinPoints      INTEGER NOT NULL DEFAULT 3,
    LossPoints     INTEGER NOT NULL DEFAULT 1,
    DrawPoints     INTEGER NOT NULL DEFAULT 2,
    MaxPaintPoints INTEGER NOT NULL DEFAULT 3,
    EloKFactor     REAL    NOT NULL DEFAULT 10,
    StartDate      TEXT    NULL,     -- 'YYYY-MM-DD'
    EndDate        TEXT    NULL,     -- 'YYYY-MM-DD'
    Status         TEXT    NOT NULL DEFAULT 'Upcoming',
    CONSTRAINT UQ_LeaguePhases_League_Number UNIQUE (LeagueId, PhaseNumber),
    CONSTRAINT UQ_LeaguePhases_Id_League UNIQUE (Id, LeagueId),   -- lets child tables prove a phase belongs to a league
    CONSTRAINT FK_LeaguePhases_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT CK_LeaguePhases_Status CHECK (Status IN ('Upcoming', 'Active', 'Finished')),
    CONSTRAINT CK_LeaguePhases_Number CHECK (PhaseNumber >= 1),
    CONSTRAINT CK_LeaguePhases_PointsLimit CHECK (PointsLimit > 0),
    CONSTRAINT CK_LeaguePhases_Scoring CHECK (WinPoints >= 0 AND LossPoints >= 0 AND DrawPoints >= 0 AND MaxPaintPoints >= 0),
    CONSTRAINT CK_LeaguePhases_K CHECK (EloKFactor > 0),
    CONSTRAINT CK_LeaguePhases_Dates CHECK (EndDate IS NULL OR StartDate IS NULL OR EndDate >= StartDate)
);
