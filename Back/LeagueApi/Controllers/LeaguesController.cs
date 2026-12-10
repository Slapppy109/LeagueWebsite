using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Enums;
using LeagueApi.PlayerPage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LeaguesController(LeagueDbContext db) : ControllerBase
{
    /// <summary>Active leagues for the landing page, with their current phase (if one is active).</summary>
    [HttpGet]
    public async Task<ActionResult<List<LeagueSummary>>> GetActive(CancellationToken cancellationToken)
    {
        var leagues = await db.Leagues
            .AsNoTracking()
            .Where(l => l.Status == LeagueStatus.Active)
            .OrderBy(l => l.Name)
            .Select(l => new LeagueSummary(
                l.Id,
                l.Name,
                l.Description,
                l.GameSystem,
                l.Status,
                l.StartDate,
                l.EndDate,
                l.Members.Count,
                l.Phases.Where(p => p.Status == PhaseStatus.Active).Select(p => p.Name).FirstOrDefault(),
                l.Phases.Where(p => p.Status == PhaseStatus.Active).Select(p => (int?)p.PointsLimit).FirstOrDefault()))
            .ToListAsync(cancellationToken);

        return leagues;
    }

    /// <summary>One league with its phases (points limit, league points, K-factor, status).</summary>
    [HttpGet("{leagueId:int}")]
    public async Task<ActionResult<LeagueDetail>> Get(int leagueId, CancellationToken cancellationToken)
    {
        var data = await PlayerPageData.LoadLeagueAsync(db, leagueId, cancellationToken);
        if (data is null) return NotFound();
        return PlayerPageBuilder.League(data);
    }
}
