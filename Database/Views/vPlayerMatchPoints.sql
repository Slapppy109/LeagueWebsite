-- One row per player per CONFIRMED match, using the league points (LP) frozen on the match at confirmation.
-- Phase scoring rules are not read here, so editing a phase later never changes past matches.
DROP VIEW IF EXISTS vw_PlayerMatchPoints;
CREATE VIEW vw_PlayerMatchPoints AS
SELECT m.LeagueId, m.PhaseId, m.Id AS MatchId, m.Player1Id AS PlayerId, m.Player1LP AS Points
FROM Matches m
WHERE m.Status = 'Played' AND m.ConfirmedAt IS NOT NULL
UNION ALL
SELECT m.LeagueId, m.PhaseId, m.Id AS MatchId, m.Player2Id AS PlayerId, m.Player2LP AS Points
FROM Matches m
WHERE m.Status = 'Played' AND m.ConfirmedAt IS NOT NULL;
