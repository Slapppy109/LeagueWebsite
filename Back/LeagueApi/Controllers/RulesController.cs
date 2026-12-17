using LeagueApi.Contracts;
using LeagueApi.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// A league's rules as players read them: the newest version a manager imported on the Manage page. Like the rest of
/// a league's pages, any signed-in user can read them.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/rules")]
public class RulesController(LeagueDbContext db) : ControllerBase
{
    /// <summary>The current rules, or 204 No Content when none have been published yet.</summary>
    [HttpGet]
    public async Task<ActionResult<RulesVersion>> Get(int leagueId, CancellationToken ct)
    {
        if (!await db.Leagues.AnyAsync(l => l.Id == leagueId, ct)) return NotFound();
        var current = await (
                from r in db.RuleVersions.AsNoTracking()
                where r.LeagueId == leagueId
                join p in db.Players on r.PublishedBy equals p.Id
                orderby r.Version descending
                select new RulesVersion(r.Version, r.FileName, r.Markdown, r.PublishedAt, p.DisplayName))
            .FirstOrDefaultAsync(ct);
        return current is null ? NoContent() : current;
    }
}
