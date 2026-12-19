using LeagueApi.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Deletes a league and everything in it: phases, rounds, rules, matches (armies, ratings, photos), point adjustments,
/// rosters, paint submissions and points, invites, notifications and memberships. Players keep their accounts and
/// other leagues. The schema has no cascading deletes, so every table that points at a league (directly or through its
/// phases, matches or invites) needs a step here: LeagueDeletionTests checks the list against the schema.
/// </summary>
public static class LeagueDeletion
{
    private const string Matches = "(SELECT Id FROM Matches WHERE LeagueId = {0})";
    private const string Phases = "(SELECT Id FROM LeaguePhases WHERE LeagueId = {0})";

    /// <summary>The SQL, in an order the foreign keys allow; {0} is the league id.</summary>
    public static readonly string[] Steps =
    [
        $"DELETE FROM Notifications WHERE LeagueId = {{0}} OR MatchId IN {Matches} OR PhaseId IN {Phases} " +
        "OR InviteId IN (SELECT Id FROM Invites WHERE LeagueId = {0})",
        $"DELETE FROM PaintSubmissions WHERE PhaseId IN {Phases}",
        $"DELETE FROM PhasePaintPoints WHERE PhaseId IN {Phases}",
        $"DELETE FROM PhaseRosters WHERE PhaseId IN {Phases}",
        "DELETE FROM RatingHistory WHERE LeagueId = {0}",
        "DELETE FROM PointAdjustments WHERE LeagueId = {0}",
        $"DELETE FROM MatchArmies WHERE MatchId IN {Matches}",
        $"DELETE FROM Photos WHERE MatchId IN {Matches}",
        "DELETE FROM Matches WHERE LeagueId = {0}",
        $"DELETE FROM PhaseRounds WHERE PhaseId IN {Phases}",
        "DELETE FROM LeaguePhases WHERE LeagueId = {0}",
        "DELETE FROM LeagueRules WHERE LeagueId = {0}",
        "DELETE FROM RuleVersions WHERE LeagueId = {0}",
        "UPDATE Invites SET ReplacedByInviteId = NULL WHERE ReplacedByInviteId IN (SELECT Id FROM Invites WHERE LeagueId = {0})",
        "DELETE FROM Invites WHERE LeagueId = {0}",
        "DELETE FROM LeagueMembers WHERE LeagueId = {0}",
        "DELETE FROM Leagues WHERE Id = {0}",
    ];

    /// <summary>
    /// Deletes the league in one transaction. Returns the ids of the photos it removed, whose files the caller deletes
    /// once this has committed (PhotoStorage).
    /// </summary>
    public static async Task<List<string>> DeleteAsync(LeagueDbContext db, int leagueId, CancellationToken ct)
    {
        var photoIds = await db.Database.SqlQueryRaw<string>(
                $"SELECT Id AS Value FROM Photos WHERE MatchId IN {Matches} " +
                $"UNION SELECT BeforePhotoId FROM PaintSubmissions WHERE PhaseId IN {Phases} AND BeforePhotoId IS NOT NULL " +
                $"UNION SELECT AfterPhotoId FROM PaintSubmissions WHERE PhaseId IN {Phases} AND AfterPhotoId IS NOT NULL", leagueId)
            .ToListAsync(ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var sql in Steps)
        {
            await db.Database.ExecuteSqlRawAsync(sql, [leagueId], ct);
        }
        await DeletePhotoRowsAsync(db, photoIds, ct);
        await tx.CommitAsync(ct);
        return photoIds;
    }

    /// <summary>Deletes Photos rows by id (also used when an account is deleted). Saved by the caller's transaction.</summary>
    public static async Task DeletePhotoRowsAsync(LeagueDbContext db, List<string> ids, CancellationToken ct)
    {
        foreach (var chunk in ids.Chunk(100))
        {
            // Only "@p0, @p1 ..." placeholders go into the SQL; the ids are parameters.
            var names = chunk.Select((_, i) => "@p" + i).ToArray();
            var parameters = chunk.Select((v, i) => new SqliteParameter("@p" + i, v)).ToArray<object>();
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"DELETE FROM Photos WHERE Id IN ({string.Join(", ", names)})", parameters, ct);
#pragma warning restore EF1002
        }
    }
}
