using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Enums;
using LeagueApi.PlayerPage;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LeagueApi.Domain;

namespace LeagueApi.Controllers;

/// <summary>The signed-in player's leagues for the My leagues page, in one request.</summary>
[ApiController]
[Route("api/me/leagues")]
public class MyLeaguesController(LeagueDbContext db, CurrentPlayer currentPlayer) : ControllerBase
{
    /// <summary>Results the player has to confirm or dispute (the red "Result to confirm" dot).</summary>
    private static readonly string[] ResultTypes = [NotificationTypes.MatchConfirmationRequested, NotificationTypes.MatchNoShowReported];

    /// <summary>
    /// Active: Active (and Draft) leagues, longest-running first. Archived: Finished leagues, most recently finished first.
    /// Managed (site admins only): every other league, since an admin manages them all. Running and upcoming leagues
    /// first (most recent start at the top), then finished ones (most recently finished first).
    /// A signed-in user who isn't a player yet (e.g. a new admin) gets empty Active and Archived lists.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<MyLeagues>> Get(CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return new MyLeagues([], [], await ManagedAsync([], ct));

        var leagueIds = await db.LeagueMembers.Where(m => m.PlayerId == me).Select(m => m.LeagueId).ToListAsync(ct);
        var toConfirm = (await db.Notifications
                .Where(n => n.RecipientPlayerId == me && n.ActionRequired && n.ResolvedAt == null && ResultTypes.Contains(n.Type))
                .Select(n => n.LeagueId)
                .ToListAsync(ct))
            .ToHashSet();

        var active = new List<MyActiveLeague>();
        var archived = new List<MyArchivedLeague>();
        foreach (var leagueId in leagueIds)
        {
            // A handful of leagues per player, so loading each league's rows separately is fine.
            var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, me.Value, ct);
            if (data is null) continue;
            if (MyLeaguesBuilder.IsArchived(data.League.Status)) archived.Add(MyLeaguesBuilder.Archived(data, me.Value));
            else active.Add(MyLeaguesBuilder.Active(data, me.Value, toConfirm.Contains(leagueId)));
        }

        return new MyLeagues(
            active.OrderBy(l => l.StartDate ?? DateOnly.MaxValue).ThenBy(l => l.Name).ToList(),
            archived.OrderByDescending(l => l.EndDate).ThenByDescending(l => l.StartDate).ThenBy(l => l.Name).ToList(),
            await ManagedAsync(leagueIds, ct));
    }

    private async Task<List<MyManagedLeague>> ManagedAsync(List<int> playing, CancellationToken ct)
    {
        if (!User.IsInRole(Roles.Admin)) return [];
        var leagues = await db.Leagues
            .AsNoTracking()
            .Where(l => !playing.Contains(l.Id))
            .Select(l => new
            {
                l.Id,
                l.Name,
                l.Status,
                l.StartDate,
                // The league's own end date; for a finished league without one, its last phase's (a running league has none).
                EndDate = l.EndDate ?? (l.Status == LeagueStatus.Finished ? l.Phases.Max(p => p.EndDate) : null),
                PlayerCount = l.Members.Count,
                PhaseCount = l.Phases.Count,
                PhaseNumber = l.Phases.Where(p => p.Status == PhaseStatus.Active).Select(p => (int?)p.PhaseNumber).FirstOrDefault(),
                PointsLimit = l.Phases.Where(p => p.Status == PhaseStatus.Active).Select(p => (int?)p.PointsLimit).FirstOrDefault(),
                l.UsesPhases,
            })
            .ToListAsync(ct);
        return leagues
            .OrderBy(l => MyLeaguesBuilder.IsArchived(l.Status))
            .ThenByDescending(l => MyLeaguesBuilder.IsArchived(l.Status) ? l.EndDate : l.StartDate)
            .ThenBy(l => l.Name)
            .Select(l => new MyManagedLeague(
                l.Id, l.Name, l.Status, l.PhaseNumber, l.PhaseCount, l.PointsLimit, l.StartDate, l.EndDate, l.PlayerCount, l.UsesPhases))
            .ToList();
    }
}
