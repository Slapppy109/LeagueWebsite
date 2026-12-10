using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.PlayerPage;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// Read-only data for the Player page. Any signed-in user can view any player in a league;
/// the flags that show edit / upload / submit / confirm buttons are only true on your own page.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/players")]
public class PlayersController(LeagueDbContext db, CurrentPlayer currentPlayer) : ControllerBase
{
    /// <summary>Everyone in the league, in standings order.</summary>
    [HttpGet]
    public async Task<ActionResult<List<PlayerListItem>>> List(int leagueId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadLeagueAsync(db, leagueId, ct);
        if (data is null) return NotFound();
        return PlayerPageBuilder.Players(data, await currentPlayer.GetIdAsync(User, ct));
    }

    /// <summary>Player card, at-a-glance and point adjustments.</summary>
    [HttpGet("{playerId:int}")]
    public async Task<ActionResult<PlayerSummary>> Summary(int leagueId, int playerId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, playerId, ct);
        if (data is null) return NotFound();
        var avatar = await db.Players.Where(p => p.Id == playerId).Select(p => p.AvatarUrl).SingleOrDefaultAsync(ct);
        return PlayerPageBuilder.Summary(data, playerId, await currentPlayer.GetIdAsync(User, ct), avatar);
    }

    /// <summary>Elo chart: the starting rating plus one point per confirmed game, and the phase bands.</summary>
    [HttpGet("{playerId:int}/elo-history")]
    public async Task<ActionResult<EloHistory>> EloHistory(int leagueId, int playerId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, playerId, ct);
        if (data is null) return NotFound();
        return PlayerPageBuilder.Elo(data, playerId);
    }

    /// <summary>Matches tab: the "Next up" game and the history grouped by phase.</summary>
    [HttpGet("{playerId:int}/matches")]
    public async Task<ActionResult<PlayerMatches>> Matches(int leagueId, int playerId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, playerId, ct);
        if (data is null) return NotFound();
        return PlayerPageBuilder.Matches(data, playerId, await currentPlayer.GetIdAsync(User, ct));
    }

    /// <summary>Roster tab: the current roster and every list used in league games (Current / Retired).</summary>
    [HttpGet("{playerId:int}/rosters")]
    public async Task<ActionResult<PlayerRosters>> Rosters(int leagueId, int playerId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, playerId, ct);
        if (data is null) return NotFound();
        return PlayerPageBuilder.Rosters(data, playerId, await currentPlayer.GetIdAsync(User, ct));
    }

    /// <summary>Painting tab: before/after photos and paint points per phase.</summary>
    [HttpGet("{playerId:int}/painting")]
    public async Task<ActionResult<List<PaintPhase>>> Painting(int leagueId, int playerId, CancellationToken ct)
    {
        var data = await PlayerPageData.LoadForPlayerAsync(db, leagueId, playerId, ct);
        if (data is null) return NotFound();
        return PlayerPageBuilder.Painting(data, playerId, await currentPlayer.GetIdAsync(User, ct));
    }
}
