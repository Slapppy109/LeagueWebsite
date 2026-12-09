-- PhaseRosters: each player's current army list for a phase (one row per player per phase).
-- Whether it can be edited is an API rule (phase Active, not frozen, no pending match, last confirmed match was a
-- loss / draw / a no-show where they were absent). IsLocked is the manager override. The API checks TotalPoints <= PointsLimit.
CREATE TABLE IF NOT EXISTS PhaseRosters (
    Id          INTEGER NOT NULL CONSTRAINT PK_PhaseRosters PRIMARY KEY AUTOINCREMENT,
    PhaseId     INTEGER NOT NULL,
    PlayerId    INTEGER NOT NULL,
    Faction     TEXT    NOT NULL,
    Detachment  TEXT    NULL,
    ListText    TEXT    NULL,
    ListUrl     TEXT    NULL,
    TotalPoints INTEGER NOT NULL,
    IsLocked    INTEGER NOT NULL DEFAULT 0,   -- boolean (0/1)
    UpdatedAt   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT UQ_PhaseRosters_Phase_Player UNIQUE (PhaseId, PlayerId),
    CONSTRAINT FK_PhaseRosters_Phases FOREIGN KEY (PhaseId) REFERENCES LeaguePhases (Id),
    CONSTRAINT FK_PhaseRosters_Players FOREIGN KEY (PlayerId) REFERENCES Players (Id),
    CONSTRAINT CK_PhaseRosters_List CHECK (ListText IS NOT NULL OR ListUrl IS NOT NULL),
    CONSTRAINT CK_PhaseRosters_Url CHECK (ListUrl IS NULL OR substr(ListUrl, 1, 8) = 'https://'),
    CONSTRAINT CK_PhaseRosters_Points CHECK (TotalPoints >= 0),
    CONSTRAINT CK_PhaseRosters_IsLocked CHECK (IsLocked IN (0, 1))
);
