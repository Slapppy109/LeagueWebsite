-- Replaces the SQL Server stored procedure usp_CreateGrowthPhases (SQLite has no stored procedures).
-- Creates the four growth-league phases for a league with the agreed rules:
--   points limit 500 / 1000 / 1500 / 2000, win LP 3 / 3 / 3 / 5, loss LP 1, draw LP 2, paint points up to 3,
--   Elo K-factor 5 / 10 / 10 / 20. Dates and status are left for the manager to set.
--
-- :LeagueId is a named parameter.
--   From the sqlite3 command line:  .parameter set :LeagueId 1   then   .read Seed/CreateGrowthPhases.sql
--   From .NET (Microsoft.Data.Sqlite): run this text as a command with cmd.Parameters.AddWithValue(":LeagueId", leagueId)
--
-- If the league already has phases, the insert fails on UQ_LeaguePhases_League_Number and nothing is added
-- (this takes the place of the procedure's "This league already has phases." error).
INSERT INTO LeaguePhases
    (LeagueId, PhaseNumber, Name, PointsLimit, WinPoints, LossPoints, DrawPoints, MaxPaintPoints, EloKFactor)
VALUES
    (:LeagueId, 1, 'Phase 1', 500,  3, 1, 2, 3, 5),
    (:LeagueId, 2, 'Phase 2', 1000, 3, 1, 2, 3, 10),
    (:LeagueId, 3, 'Phase 3', 1500, 3, 1, 2, 3, 10),
    (:LeagueId, 4, 'Phase 4', 2000, 5, 1, 2, 3, 20);
