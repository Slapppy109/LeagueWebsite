-- PaintSubmissions: one row per player per phase with a before photo (start of phase) and an after photo (end).
-- The before photo comes first: when a phase starts, every player is asked for it (a BeforePhotoRequested
-- notification), and an after photo can't be saved without one (CK_PaintSubmissions_AfterNeedsBefore).
-- Timestamps are set by the server. Uploads are allowed only while the phase is Active (API rule).
CREATE TABLE IF NOT EXISTS PaintSubmissions (
    Id            INTEGER NOT NULL CONSTRAINT PK_PaintSubmissions PRIMARY KEY AUTOINCREMENT,
    PhaseId       INTEGER NOT NULL,
    PlayerId      INTEGER NOT NULL,
    Description   TEXT    NOT NULL DEFAULT '',
    BeforePhotoId TEXT    NULL,
    BeforeAt      TEXT    NULL,
    AfterPhotoId  TEXT    NULL,
    AfterAt       TEXT    NULL,
    CONSTRAINT UQ_PaintSubmissions_Phase_Player UNIQUE (PhaseId, PlayerId),
    CONSTRAINT FK_PaintSubmissions_Phases FOREIGN KEY (PhaseId) REFERENCES LeaguePhases (Id),
    CONSTRAINT FK_PaintSubmissions_Players FOREIGN KEY (PlayerId) REFERENCES Players (Id),
    CONSTRAINT FK_PaintSubmissions_Before FOREIGN KEY (BeforePhotoId) REFERENCES Photos (Id),
    CONSTRAINT FK_PaintSubmissions_After FOREIGN KEY (AfterPhotoId) REFERENCES Photos (Id),
    CONSTRAINT CK_PaintSubmissions_BeforePair CHECK ((BeforePhotoId IS NULL AND BeforeAt IS NULL) OR (BeforePhotoId IS NOT NULL AND BeforeAt IS NOT NULL)),
    CONSTRAINT CK_PaintSubmissions_AfterPair CHECK ((AfterPhotoId IS NULL AND AfterAt IS NULL) OR (AfterPhotoId IS NOT NULL AND AfterAt IS NOT NULL)),
    CONSTRAINT CK_PaintSubmissions_AfterNeedsBefore CHECK (AfterPhotoId IS NULL OR BeforePhotoId IS NOT NULL)
);
