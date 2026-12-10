-- Notifications: in-app only. ActionRequired = 1 rows act as a to-do list (e.g. confirm a match result, or upload
-- the before photo at the start of a phase); ResolvedAt is set by the API when the action is done, whichever screen
-- it was done from.
CREATE TABLE IF NOT EXISTS Notifications (
    Id                INTEGER NOT NULL CONSTRAINT PK_Notifications PRIMARY KEY AUTOINCREMENT,
    RecipientPlayerId INTEGER NOT NULL,
    LeagueId          INTEGER NOT NULL,
    Type              TEXT    NOT NULL,   -- MatchConfirmationRequested, MatchConfirmed, MatchDisputed, MatchNoShowReported, BeforePhotoRequested, LeagueInviteReceived, InviteAccepted, InviteDeclined, PaintPointsAwarded, PointsAdjusted, PhaseActivated, RosterUnlocked ...
    Message           TEXT    NOT NULL,
    MatchId           INTEGER NULL,
    PhaseId           INTEGER NULL,
    InviteId          INTEGER NULL,   -- LeagueInviteReceived / InviteAccepted / InviteDeclined
    ActionRequired    INTEGER NOT NULL DEFAULT 0,   -- boolean (0/1)
    CreatedAt         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    ReadAt            TEXT    NULL,
    ResolvedAt        TEXT    NULL,
    CONSTRAINT FK_Notifications_Players FOREIGN KEY (RecipientPlayerId) REFERENCES Players (Id),
    CONSTRAINT FK_Notifications_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT FK_Notifications_Matches FOREIGN KEY (MatchId) REFERENCES Matches (Id),
    CONSTRAINT FK_Notifications_Phases FOREIGN KEY (PhaseId) REFERENCES LeaguePhases (Id),
    CONSTRAINT FK_Notifications_Invites FOREIGN KEY (InviteId) REFERENCES Invites (Id),
    CONSTRAINT CK_Notifications_ActionRequired CHECK (ActionRequired IN (0, 1))
);

-- Unread count and list
CREATE INDEX IF NOT EXISTS IX_Notifications_Recipient ON Notifications (RecipientPlayerId, ReadAt, CreatedAt DESC);

-- No duplicate pending notification of the same type for the same match and recipient
CREATE UNIQUE INDEX IF NOT EXISTS UX_Notifications_PendingPerMatch ON Notifications (RecipientPlayerId, Type, MatchId)
    WHERE ResolvedAt IS NULL AND MatchId IS NOT NULL;

-- Start of a phase: each player is asked to upload a before photo first. At most one open request per player per phase.
CREATE UNIQUE INDEX IF NOT EXISTS UX_Notifications_OpenBeforePhoto ON Notifications (RecipientPlayerId, PhaseId)
    WHERE Type = 'BeforePhotoRequested' AND ResolvedAt IS NULL;
