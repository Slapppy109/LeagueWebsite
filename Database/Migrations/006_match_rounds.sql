-- Rounds for the Matches page:
--   Matches.RoundNumber  which round of the phase a game belongs to (1, 2, 3 ...)
--   PhaseRounds          each round's start date and "play by" deadline (UTC)
-- Existing games are numbered for you, in the order they were played (else created): each goes in the round after the
-- later of its two players' previous games in that phase, so nobody has two games in one round. Cancelled games stay
-- in round 1. Check the result and fix any round by hand, e.g.
--   UPDATE Matches SET RoundNumber = 3 WHERE Id = 42;
-- Then add the dates of the round being played now, e.g.
--   INSERT INTO PhaseRounds (PhaseId, RoundNumber, StartsOn, PlayBy) VALUES (2, 4, '2026-12-09', '2026-12-15 04:59:00');
-- Run once, from the Database folder, after 005:  sqlite3 league.db ".read Migrations/006_match_rounds.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if RoundNumber is already there.
ALTER TABLE Matches ADD COLUMN RoundNumber INTEGER NOT NULL DEFAULT 1
    CONSTRAINT CK_Matches_RoundNumber CHECK (RoundNumber >= 1);

-- Work the numbers out in a scratch table, in date order. SQLite updates its rows in Seq order and each row sees the
-- rows updated before it, so a game can look up its players' previous rounds.
CREATE TEMP TABLE RoundFill (
    Seq         INTEGER PRIMARY KEY,
    MatchId     INTEGER NOT NULL,
    PhaseId     INTEGER NOT NULL,
    Player1Id   INTEGER NOT NULL,
    Player2Id   INTEGER NOT NULL,
    RoundNumber INTEGER NOT NULL DEFAULT 0
);
INSERT INTO RoundFill (MatchId, PhaseId, Player1Id, Player2Id)
    SELECT Id, PhaseId, Player1Id, Player2Id FROM Matches WHERE Status <> 'Cancelled'
    ORDER BY PhaseId, coalesce(PlayedAt, CreatedAt), Id;
UPDATE RoundFill SET RoundNumber = 1 + coalesce(
    (SELECT max(e.RoundNumber) FROM RoundFill e
      WHERE e.PhaseId = RoundFill.PhaseId AND e.Seq < RoundFill.Seq
        AND (e.Player1Id IN (RoundFill.Player1Id, RoundFill.Player2Id)
             OR e.Player2Id IN (RoundFill.Player1Id, RoundFill.Player2Id))), 0);
UPDATE Matches SET RoundNumber = (SELECT f.RoundNumber FROM RoundFill f WHERE f.MatchId = Matches.Id)
    WHERE Id IN (SELECT MatchId FROM RoundFill);
DROP TABLE RoundFill;

CREATE INDEX IF NOT EXISTS IX_Matches_League_Phase_Round ON Matches (LeagueId, PhaseId, RoundNumber);

.read Tables/PhaseRounds.sql
