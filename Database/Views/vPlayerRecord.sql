-- Win/loss/draw record per player per phase from confirmed matches.
-- No-shows are counted separately: WinsByDefault (opponent did not show) and NoShows (this player did not show).
DROP VIEW IF EXISTS vw_PlayerRecord;
CREATE VIEW vw_PlayerRecord AS
WITH sides AS (
    SELECT LeagueId, PhaseId, Player1Id AS PlayerId, WinnerId, ResultType, NoShowPlayerId
    FROM Matches
    WHERE Status = 'Played' AND ConfirmedAt IS NOT NULL
    UNION ALL
    SELECT LeagueId, PhaseId, Player2Id AS PlayerId, WinnerId, ResultType, NoShowPlayerId
    FROM Matches
    WHERE Status = 'Played' AND ConfirmedAt IS NOT NULL
)
SELECT LeagueId,
       PhaseId,
       PlayerId,
       SUM(CASE WHEN ResultType = 'Played' AND WinnerId = PlayerId THEN 1 ELSE 0 END)                            AS Wins,
       SUM(CASE WHEN ResultType = 'Played' AND WinnerId IS NOT NULL AND WinnerId <> PlayerId THEN 1 ELSE 0 END) AS Losses,
       SUM(CASE WHEN ResultType = 'Played' AND WinnerId IS NULL THEN 1 ELSE 0 END)                                AS Draws,
       SUM(CASE WHEN ResultType = 'NoShow' AND NoShowPlayerId <> PlayerId THEN 1 ELSE 0 END)                      AS WinsByDefault,
       SUM(CASE WHEN ResultType = 'NoShow' AND NoShowPlayerId = PlayerId THEN 1 ELSE 0 END)                       AS NoShows
FROM sides
GROUP BY LeagueId, PhaseId, PlayerId;
