-- MatchArmies: snapshot of each player's roster, copied from PhaseRosters when a result is submitted.
-- Not created for no-show matches. Needs either pasted text or a link (or both).
CREATE TABLE IF NOT EXISTS MatchArmies (
    MatchId     INTEGER NOT NULL,
    PlayerId    INTEGER NOT NULL,
    Faction     TEXT    NOT NULL,
    Detachment  TEXT    NULL,
    ListText    TEXT    NULL,
    ListUrl     TEXT    NULL,
    TotalPoints INTEGER NOT NULL,
    ForceDisposition TEXT NULL,           -- the disposition picked for this battle (defaults to the roster's)
    CONSTRAINT PK_MatchArmies PRIMARY KEY (MatchId, PlayerId),
    CONSTRAINT FK_MatchArmies_Matches FOREIGN KEY (MatchId) REFERENCES Matches (Id),
    CONSTRAINT FK_MatchArmies_Players FOREIGN KEY (PlayerId) REFERENCES Players (Id),
    CONSTRAINT CK_MatchArmies_List CHECK (ListText IS NOT NULL OR ListUrl IS NOT NULL),
    CONSTRAINT CK_MatchArmies_Url CHECK (ListUrl IS NULL OR substr(ListUrl, 1, 8) = 'https://'),
    CONSTRAINT CK_MatchArmies_Points CHECK (TotalPoints >= 0),
    CONSTRAINT CK_MatchArmies_ForceDisposition CHECK (ForceDisposition IS NULL OR ForceDisposition IN ('TakeAndHold', 'Disruption', 'PurgeTheFoe', 'PriorityAssets', 'Reconnaissance'))
);
