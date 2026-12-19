using LeagueApi.Data;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Who manages a league: its managers by league role (LeagueMembers.Role = Manager) and every site admin, who manages
/// every league even one they don't play in (SiteAdmins). Every manager check goes through here.
/// </summary>
public static class LeagueManagers
{
    /// <summary>The leagues a player manages by their league role (site admins manage every league on top of these).</summary>
    public static IQueryable<int> LeagueIds(LeagueDbContext db, int playerId) =>
        db.LeagueMembers.Where(m => m.PlayerId == playerId && m.Role == MemberRole.Manager).Select(m => m.LeagueId);

    /// <summary>Whether a player may manage the league: a site admin (<paramref name="isSiteAdmin"/>) or a manager by role.</summary>
    public static async Task<bool> ManagesAsync(LeagueDbContext db, int playerId, bool isSiteAdmin, int leagueId, CancellationToken ct) =>
        isSiteAdmin || await LeagueIds(db, playerId).ContainsAsync(leagueId, ct);

    /// <summary>Everyone who manages the league: its managers by role and every site admin with a player profile.</summary>
    public static IQueryable<int> PlayerIds(LeagueDbContext db, int leagueId) =>
        db.LeagueMembers.Where(m => m.LeagueId == leagueId && m.Role == MemberRole.Manager).Select(m => m.PlayerId)
            .Union(SiteAdmins.PlayerIds(db));
}
