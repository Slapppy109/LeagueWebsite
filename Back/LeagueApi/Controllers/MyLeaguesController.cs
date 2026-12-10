using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.PlayerPage;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>The signed-in player's leagues for the My leagues page, in one request.</summary>
[ApiController]
[Route("api/me/leagues")]
public class MyLeaguesController(LeagueDbContext db, CurrentPlayer currentPlayer) : ControllerBase
{
    /// <summary>Results the player has to confirm or dispute (the red "Result to confirm" dot).</summary>
    private static readonly string[] ResultTypes = ["MatchConfirmationRequested", "MatchNoShowReported"];

    /// <summary>
    /// Active: Active (and Draft) leagues, longest-running first. Archived: Finished leagues, most recently finished first.
    /// A signed-in user who isn't a player yet (e.g. a new admin) gets two empty lists.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<MyLeagues>> Get(CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return new MyLeagues([], []);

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
            archived.OrderByDescending(l => l.EndDate).ThenByDescending(l => l.StartDate).ThenBy(l => l.Name).ToList());
    }
}
