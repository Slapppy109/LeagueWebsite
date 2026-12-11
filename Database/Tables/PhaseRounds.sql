-- PhaseRounds: the rounds of a phase and when each one must be played by.
--   A match belongs to a round through Matches (PhaseId, RoundNumber). A round with no row here still works:
--   it just has no dates (the Matches page then shows the dates the games were played instead).
--   StartsOn is a date ('YYYY-MM-DD'). PlayBy is a UTC timestamp: the deadline shown as "Play by" on the Matches page.
CREATE TABLE IF NOT EXISTS PhaseRounds (
    Id          INTEGER NOT NULL CONSTRAINT PK_PhaseRounds PRIMARY KEY AUTOINCREMENT,
    PhaseId     INTEGER NOT NULL,
    RoundNumber INTEGER NOT NULL,
    StartsOn    TEXT    NULL,     -- 'YYYY-MM-DD'
    PlayBy      TEXT    NULL,     -- UTC timestamp
    CreatedAt   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT UQ_PhaseRounds_Phase_Round UNIQUE (PhaseId, RoundNumber),
    CONSTRAINT FK_PhaseRounds_Phases FOREIGN KEY (PhaseId) REFERENCES LeaguePhases (Id),
    CONSTRAINT CK_PhaseRounds_Number CHECK (RoundNumber >= 1),
    CONSTRAINT CK_PhaseRounds_Dates CHECK (PlayBy IS NULL OR StartsOn IS NULL OR substr(PlayBy, 1, 10) >= StartsOn)
);
