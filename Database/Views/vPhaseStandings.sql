-- Same as vw_LeagueStandings but per phase. The floor at 0 is applied within each phase, so the sum of the
-- phase TotalPoints can differ from the league TotalPoints when a player goes negative in one phase.
-- Needs vw_PlayerMatchPoints.
DROP VIEW IF EXISTS vw_PhaseStandings;
CREATE VIEW vw_PhaseStandings AS
WITH base AS (
    SELECT ph.LeagueId,
           ph.Id AS PhaseId,
           ph.PhaseNumber,
           lm.PlayerId,
           pl.DisplayName,
           lm.CurrentElo,
           IFNULL(mp.MatchPoints, 0)       AS MatchPoints,
           IFNULL(pp.PaintPoints, 0)       AS PaintPoints,
           IFNULL(adj.AdjustmentPoints, 0) AS AdjustmentPoints
    FROM LeaguePhases ph
    JOIN LeagueMembers lm ON lm.LeagueId = ph.LeagueId
    JOIN Players pl ON pl.Id = lm.PlayerId
    LEFT JOIN (SELECT PhaseId, PlayerId, SUM(Points) AS MatchPoints
               FROM vw_PlayerMatchPoints
               GROUP BY PhaseId, PlayerId) mp
           ON mp.PhaseId = ph.Id AND mp.PlayerId = lm.PlayerId
    LEFT JOIN (SELECT PhaseId, PlayerId, SUM(PointsAwarded) AS PaintPoints
               FROM PhasePaintPoints
               GROUP BY PhaseId, PlayerId) pp
           ON pp.PhaseId = ph.Id AND pp.PlayerId = lm.PlayerId
    LEFT JOIN (SELECT PhaseId, PlayerId, SUM(Points) AS AdjustmentPoints
               FROM PointAdjustments
               WHERE RevokedAt IS NULL
               GROUP BY PhaseId, PlayerId) adj
           ON adj.PhaseId = ph.Id AND adj.PlayerId = lm.PlayerId
),
totals AS (
    SELECT *, MatchPoints + PaintPoints + AdjustmentPoints AS RawTotal
    FROM base
)
SELECT LeagueId, PhaseId, PhaseNumber, PlayerId, DisplayName, CurrentElo,
       MatchPoints, PaintPoints, AdjustmentPoints, RawTotal,
       MAX(RawTotal, 0) AS TotalPoints,
       RANK() OVER (PARTITION BY PhaseId
                    ORDER BY MAX(RawTotal, 0) DESC, CurrentElo DESC) AS Position
FROM totals;
