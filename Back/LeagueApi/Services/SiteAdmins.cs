using LeagueApi.Auth;
using LeagueApi.Data;

namespace LeagueApi.Services;

/// <summary>
/// Site admins count as a manager of every league, whether or not they play in it. League managers are stored per
/// league (LeagueMembers.Role); admins are an Identity role, so code that looks for "the league's managers" adds these.
/// </summary>
public static class SiteAdmins
{
    /// <summary>Player ids of every site admin (admins without a player profile can't receive notifications).</summary>
    public static IQueryable<int> PlayerIds(LeagueDbContext db) =>
        from userRole in db.UserRoles
        join role in db.Roles on userRole.RoleId equals role.Id
        where role.Name == Roles.Admin
        join player in db.Players on userRole.UserId equals player.UserId
        select player.Id;
}
