using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>The signed-in player edits their own roster for the active phase. There is no way to edit someone else's.</summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/roster")]
public class RosterController(LeagueDbContext db, CurrentPlayer currentPlayer) : ControllerBase
{
    public const int MaxListLength = 20_000;

    [HttpPut]
    public async Task<IActionResult> Update(int leagueId, UpdateRosterRequest request, CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return Forbid();
        if (!await db.LeagueMembers.AnyAsync(m => m.LeagueId == leagueId && m.PlayerId == me, ct))
            return Problem(detail: "You're not in this league.", statusCode: StatusCodes.Status403Forbidden);

        var phases = await db.LeaguePhases.Where(p => p.LeagueId == leagueId && p.Status == PhaseStatus.Active).ToListAsync(ct);
        var phase = phases.FirstOrDefault();
        if (phase is null) return Problem(detail: "No phase is active, so rosters can't be changed.", statusCode: StatusCodes.Status409Conflict);

        var faction = request.Faction?.Trim();
        var list = request.List?.Trim();
        if (string.IsNullOrEmpty(faction) || faction.Length > 100) return Problem(detail: "Choose a faction.", statusCode: 400);
        if (request.ForceDisposition is null) return Problem(detail: "Pick your force disposition.", statusCode: 400);
        if (string.IsNullOrEmpty(list)) return Problem(detail: "Paste your list or a link to it.", statusCode: 400);
        if (list.Length > MaxListLength) return Problem(detail: $"The list is too long (max {MaxListLength:N0} characters).", statusCode: 400);
        if (request.TotalPoints <= 0 || request.TotalPoints > phase.PointsLimit)
            return Problem(detail: $"Total points must be between 1 and the phase limit of {phase.PointsLimit}.", statusCode: 400);

        // A single http(s) link is stored as a link (shown as a link); anything else is plain text.
        var isLink = !list.Any(char.IsWhiteSpace) && Uri.TryCreate(list, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http");
        if (isLink)
        {
            var link = Links.NormalizeHttps(list);
            if (link is null) return Problem(detail: "Links must start with https://", statusCode: 400);
            list = link;
        }

        var roster = await db.PhaseRosters.SingleOrDefaultAsync(r => r.PhaseId == phase.Id && r.PlayerId == me, ct);
        var matches = await db.Matches.Where(m => m.PhaseId == phase.Id && (m.Player1Id == me || m.Player2Id == me)).ToListAsync(ct);
        var rule = RosterRules.Evaluate(me.Value, phase, roster, matches);
        if (!rule.CanEdit) return Problem(detail: rule.Reason, statusCode: StatusCodes.Status409Conflict);

        if (roster is null)
        {
            roster = new PhaseRoster { PhaseId = phase.Id, PlayerId = me.Value };
            db.PhaseRosters.Add(roster);
        }
        roster.Faction = faction;
        roster.Detachment = null;
        roster.ListText = isLink ? null : list;
        roster.ListUrl = isLink ? list : null;
        roster.TotalPoints = request.TotalPoints;
        roster.ForceDisposition = request.ForceDisposition;
        roster.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
