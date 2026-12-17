-- Matches: one row per game (played or no-show).
--   VP = victory points scored in the game. LP = league points, frozen when the match is confirmed.
--   ResultType 'NoShow' => the opponent wins by default: VP are set by the API to NoShowWinnerScore (80) and 0,
--   LP = phase WinPoints for the present player and 0 for the absent player, and Elo is skipped.
-- Rounds: RoundNumber is the round of the phase the game belongs to (round dates and the "play by" deadline are in
--   PhaseRounds). A player should have at most one game per round; the API doesn't schedule games, so that isn't enforced here.
-- Confirmation: ConfirmedAt marks the match as confirmed (and therefore locked).
--   ConfirmedBy is the confirming player; AutoConfirmed = 1 is used when the 48-hour auto-confirm job confirms it.
CREATE TABLE IF NOT EXISTS Matches (
    Id              INTEGER NOT NULL CONSTRAINT PK_Matches PRIMARY KEY AUTOINCREMENT,
    LeagueId        INTEGER NOT NULL,
    PhaseId         INTEGER NOT NULL,
    RoundNumber     INTEGER NOT NULL DEFAULT 1,
    Player1Id       INTEGER NOT NULL,
    Player2Id       INTEGER NOT NULL,
    Status          TEXT    NOT NULL DEFAULT 'Scheduled',
    PlayedAt        TEXT    NULL,
    MissionName     TEXT    NULL,
    Player1VP       INTEGER NULL,
    Player2VP       INTEGER NULL,
    WinnerId        INTEGER NULL,     -- NULL on a played match = draw
    ResultType      TEXT    NOT NULL DEFAULT 'Played',
    NoShowPlayerId  INTEGER NULL,
    Player1LP       INTEGER NULL,
    Player2LP       INTEGER NULL,
    SubmittedBy     INTEGER NULL,
    SubmittedAt     TEXT    NULL,     -- starts the 48-hour auto-confirm clock
    ConfirmedBy     INTEGER NULL,
    ConfirmedAt     TEXT    NULL,
    AutoConfirmed   INTEGER NOT NULL DEFAULT 0,   -- boolean (0/1)
    BattleReportUrl TEXT    NULL,
    Notes           TEXT    NULL,
    DisputedBy      INTEGER NULL,     -- the player who disputed the result (Status 'Disputed' while open)
    DisputedAt      TEXT    NULL,
    DisputeReason   TEXT    NULL,     -- their reason, up to 500 characters
    CreatedAt       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    -- the phase must belong to the same league
    CONSTRAINT FK_Matches_Phase_League FOREIGN KEY (PhaseId, LeagueId) REFERENCES LeaguePhases (Id, LeagueId),
    -- both players must be members of that league
    CONSTRAINT FK_Matches_Player1_Member FOREIGN KEY (LeagueId, Player1Id) REFERENCES LeagueMembers (LeagueId, PlayerId),
    CONSTRAINT FK_Matches_Player2_Member FOREIGN KEY (LeagueId, Player2Id) REFERENCES LeagueMembers (LeagueId, PlayerId),
    CONSTRAINT FK_Matches_Winner FOREIGN KEY (WinnerId) REFERENCES Players (Id),
    CONSTRAINT FK_Matches_SubmittedBy FOREIGN KEY (SubmittedBy) REFERENCES Players (Id),
    CONSTRAINT FK_Matches_ConfirmedBy FOREIGN KEY (ConfirmedBy) REFERENCES Players (Id),
    CONSTRAINT FK_Matches_DisputedBy FOREIGN KEY (DisputedBy) REFERENCES Players (Id),
    CONSTRAINT CK_Matches_Status CHECK (Status IN ('Scheduled', 'Played', 'Cancelled', 'Disputed')),
    CONSTRAINT CK_Matches_ResultType CHECK (ResultType IN ('Played', 'NoShow')),
    CONSTRAINT CK_Matches_RoundNumber CHECK (RoundNumber >= 1),
    CONSTRAINT CK_Matches_AutoConfirmed CHECK (AutoConfirmed IN (0, 1)),
    CONSTRAINT CK_Matches_DifferentPlayers CHECK (Player1Id <> Player2Id),
    CONSTRAINT CK_Matches_Winner CHECK (WinnerId IS NULL OR WinnerId IN (Player1Id, Player2Id)),
    CONSTRAINT CK_Matches_NoShow CHECK (
        (ResultType = 'Played' AND NoShowPlayerId IS NULL) OR
        (ResultType = 'NoShow' AND NoShowPlayerId IN (Player1Id, Player2Id))),
    CONSTRAINT CK_Matches_Confirmation CHECK (
        (ConfirmedAt IS NULL AND ConfirmedBy IS NULL AND AutoConfirmed = 0) OR
        (ConfirmedAt IS NOT NULL AND (ConfirmedBy IS NOT NULL OR AutoConfirmed = 1))),
    CONSTRAINT CK_Matches_LPOnConfirm CHECK (ConfirmedAt IS NULL OR (Player1LP IS NOT NULL AND Player2LP IS NOT NULL)),
    CONSTRAINT CK_Matches_NonNegative CHECK (
        (Player1VP IS NULL OR Player1VP >= 0) AND (Player2VP IS NULL OR Player2VP >= 0) AND
        (Player1LP IS NULL OR Player1LP >= 0) AND (Player2LP IS NULL OR Player2LP >= 0)),
    CONSTRAINT CK_Matches_BattleReportUrl CHECK (BattleReportUrl IS NULL OR substr(BattleReportUrl, 1, 8) = 'https://')
);

-- Schedule / results lists
CREATE INDEX IF NOT EXISTS IX_Matches_League_Phase_PlayedAt ON Matches (LeagueId, PhaseId, PlayedAt);

-- Matches page: the games of each round
CREATE INDEX IF NOT EXISTS IX_Matches_League_Phase_Round ON Matches (LeagueId, PhaseId, RoundNumber);

-- "All matches for a player": one index per player column, SQLite can use both for OR queries
CREATE INDEX IF NOT EXISTS IX_Matches_Player1 ON Matches (Player1Id, LeagueId, PhaseId);
CREATE INDEX IF NOT EXISTS IX_Matches_Player2 ON Matches (Player2Id, LeagueId, PhaseId);

-- Auto-confirm job and reminders: only unconfirmed submitted matches
CREATE INDEX IF NOT EXISTS IX_Matches_PendingConfirmation ON Matches (SubmittedAt)
    WHERE ConfirmedAt IS NULL AND SubmittedAt IS NOT NULL;
