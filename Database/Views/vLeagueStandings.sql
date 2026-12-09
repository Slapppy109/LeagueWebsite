-- League leaderboard: match LP + paint points + (non-revoked) adjustments.
-- RawTotal can be negative; TotalPoints is floored at 0. Ties on TotalPoints are broken by CurrentElo.
-- Needs vw_PlayerMatchPoints.
DROP VIEW IF EXISTS vw_LeagueStandings;
CREATE VIEW vw_LeagueStandings AS
WITH base AS (
    SELECT lm.LeagueId,
           lm.PlayerId,
           pl.DisplayName,
           lm.CurrentElo,
           IFNULL(mp.MatchPoints, 0)      AS MatchPoints,
           IFNULL(pp.PaintPoints, 0)      AS PaintPoints,
           IFNULL(adj.AdjustmentPoints, 0) AS AdjustmentPoints
    FROM LeagueMembers lm
    JOIN Players pl ON pl.Id = lm.PlayerId
    LEFT JOIN (SELECT LeagueId, PlayerId, SUM(Points) AS MatchPoints
               FROM vw_PlayerMatchPoints
               GROUP BY LeagueId, PlayerId) mp
           ON mp.LeagueId = lm.LeagueId AND mp.PlayerId = lm.PlayerId
    LEFT JOIN (SELECT ph.LeagueId, x.PlayerId, SUM(x.PointsAwarded) AS PaintPoints
               FROM PhasePaintPoints x
               JOIN LeaguePhases ph ON ph.Id = x.PhaseId
               GROUP BY ph.LeagueId, x.PlayerId) pp
           ON pp.LeagueId = lm.LeagueId AND pp.PlayerId = lm.PlayerId
    LEFT JOIN (SELECT LeagueId, PlayerId, SUM(Points) AS AdjustmentPoints
               FROM PointAdjustments
               WHERE RevokedAt IS NULL
               GROUP BY LeagueId, PlayerId) adj
           ON adj.LeagueId = lm.LeagueId AND adj.PlayerId = lm.PlayerId
),
totals AS (
    SELECT *, MatchPoints + PaintPoints + AdjustmentPoints AS RawTotal
    FROM base
)
SELECT LeagueId, PlayerId, DisplayName, CurrentElo,
       MatchPoints, PaintPoints, AdjustmentPoints, RawTotal,
       MAX(RawTotal, 0) AS TotalPoints,
       RANK() OVER (PARTITION BY LeagueId
                    ORDER BY MAX(RawTotal, 0) DESC, CurrentElo DESC) AS Position
FROM totals;
