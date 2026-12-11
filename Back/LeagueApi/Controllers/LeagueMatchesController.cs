using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.PlayerPage;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace LeagueApi.Controllers;

/// <summary>
/// Read-only data for the Matches page. Like the Player page, any signed-in user can view any league; IsMe / IsMine
/// mark the viewer's own games. Results are entered and confirmed from your own Player page (MatchesController).
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/matches")]
public class LeagueMatchesController(LeagueDbContext db, CurrentPlayer currentPlayer) : ControllerBase
{
    /// <summary>The current round (with its "play by" deadline) and every earlier round, newest first.</summary>
    [HttpGet]
    public async Task<ActionResult<LeagueMatches>> List(int leagueId, CancellationToken ct)
    {
        var data = await LeagueMatchesBuilder.LoadAsync(db, leagueId, ct);
        if (data is null) return NotFound();
        return LeagueMatchesBuilder.Build(data, await currentPlayer.GetIdAsync(User, ct));
    }
}
