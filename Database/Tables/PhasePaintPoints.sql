-- PhasePaintPoints: paint points awarded by a manager at the end of a phase (one row per player per phase).
-- The upper limit is LeaguePhases.MaxPaintPoints (3) and is validated in the API, not here.
CREATE TABLE IF NOT EXISTS PhasePaintPoints (
    Id            INTEGER NOT NULL CONSTRAINT PK_PhasePaintPoints PRIMARY KEY AUTOINCREMENT,
    PhaseId       INTEGER NOT NULL,
    PlayerId      INTEGER NOT NULL,
    PointsAwarded INTEGER NOT NULL,
    ConfirmedBy   INTEGER NOT NULL,
    ConfirmedAt   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    Notes         TEXT    NULL,
    CONSTRAINT UQ_PhasePaintPoints_Phase_Player UNIQUE (PhaseId, PlayerId),
    CONSTRAINT FK_PhasePaintPoints_Phases FOREIGN KEY (PhaseId) REFERENCES LeaguePhases (Id),
    CONSTRAINT FK_PhasePaintPoints_Players FOREIGN KEY (PlayerId) REFERENCES Players (Id),
    CONSTRAINT FK_PhasePaintPoints_ConfirmedBy FOREIGN KEY (ConfirmedBy) REFERENCES Players (Id),
    CONSTRAINT CK_PhasePaintPoints_Points CHECK (PointsAwarded >= 0)
);
