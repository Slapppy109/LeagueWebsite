-- PointAdjustments: signed league-point changes (negative = deduction). Public to league members.
-- Reversing one sets RevokedAt/RevokedBy; rows are never deleted. Does not affect Elo.
CREATE TABLE IF NOT EXISTS PointAdjustments (
    Id        INTEGER NOT NULL CONSTRAINT PK_PointAdjustments PRIMARY KEY AUTOINCREMENT,
    LeagueId  INTEGER NOT NULL,
    PhaseId   INTEGER NOT NULL,
    PlayerId  INTEGER NOT NULL,
    Points    INTEGER NOT NULL,
    Reason    TEXT    NOT NULL,
    IssuedBy  INTEGER NOT NULL,
    CreatedAt TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    MatchId   INTEGER NULL,
    RevokedAt TEXT    NULL,
    RevokedBy INTEGER NULL,
    CONSTRAINT FK_PointAdjustments_Phase_League FOREIGN KEY (PhaseId, LeagueId) REFERENCES LeaguePhases (Id, LeagueId),
    CONSTRAINT FK_PointAdjustments_Member FOREIGN KEY (LeagueId, PlayerId) REFERENCES LeagueMembers (LeagueId, PlayerId),
    CONSTRAINT FK_PointAdjustments_IssuedBy FOREIGN KEY (IssuedBy) REFERENCES Players (Id),
    CONSTRAINT FK_PointAdjustments_RevokedBy FOREIGN KEY (RevokedBy) REFERENCES Players (Id),
    CONSTRAINT FK_PointAdjustments_Matches FOREIGN KEY (MatchId) REFERENCES Matches (Id),
    CONSTRAINT CK_PointAdjustments_Points CHECK (Points <> 0),
    CONSTRAINT CK_PointAdjustments_Revoked CHECK ((RevokedAt IS NULL AND RevokedBy IS NULL) OR (RevokedAt IS NOT NULL AND RevokedBy IS NOT NULL))
);

-- Standings only sum active (non-revoked) adjustments
CREATE INDEX IF NOT EXISTS IX_PointAdjustments_Active ON PointAdjustments (LeagueId, PlayerId, PhaseId, Points)
    WHERE RevokedAt IS NULL;
