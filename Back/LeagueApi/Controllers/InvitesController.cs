using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// Invite management. Admins can invite to any league or to no league; league managers can invite to the
/// leagues they manage and see/revoke those leagues' invites.
/// </summary>
[ApiController]
[Route("api/invites")]
public class InvitesController(LeagueDbContext db, UserManager<IdentityUser> userManager) : ControllerBase
{
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    /// <summary>Leagues the current user can create invites for.</summary>
    [HttpGet("options")]
    public async Task<ActionResult<InviteOptions>> GetOptions(CancellationToken cancellationToken)
    {
        List<InviteLeagueOption> leagues;
        if (IsAdmin)
        {
            leagues = await db.Leagues
                .AsNoTracking()
                .OrderBy(l => l.Name)
                .Select(l => new InviteLeagueOption(l.Id, l.Name, l.Status))
                .ToListAsync(cancellationToken);
        }
        else
        {
            var userId = userManager.GetUserId(User)!;
            leagues = await db.LeagueMembers
                .AsNoTracking()
                .Where(m => m.Player.UserId == userId && m.Role == MemberRole.Manager)
                .OrderBy(m => m.League.Name)
                .Select(m => new InviteLeagueOption(m.LeagueId, m.League.Name, m.League.Status))
                .ToListAsync(cancellationToken);
        }

        return new InviteOptions(IsAdmin, leagues);
    }

    [HttpPost]
    public async Task<ActionResult<CreatedInvite>> Create(CreateInviteRequest request, CancellationToken cancellationToken)
    {
        if (request.LeagueId is int leagueId)
        {
            if (!await db.Leagues.AnyAsync(l => l.Id == leagueId, cancellationToken))
            {
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "League not found.");
            }
            if (!IsAdmin && !(await GetManagedLeagueIdsAsync(cancellationToken)).Contains(leagueId))
            {
                return Forbid();
            }
        }
        else if (!IsAdmin)
        {
            return Forbid();
        }

        var now = DateTime.UtcNow;
        var code = InviteCodes.Generate();
        var invite = new Invite
        {
            CodeHash = InviteCodes.Hash(code),
            LeagueId = request.LeagueId,
            CreatedByUserId = userManager.GetUserId(User)!,
            CreatedAt = now,
            ExpiresAt = now.AddDays(request.ExpiresInDays)
        };
        db.Invites.Add(invite);
        await db.SaveChangesAsync(cancellationToken);

        return new CreatedInvite(invite.Id, code, invite.LeagueId, invite.ExpiresAt);
    }

    /// <summary>Most recent 200 invites the current user can see.</summary>
    [HttpGet]
    public async Task<ActionResult<List<InviteSummary>>> List(CancellationToken cancellationToken)
    {
        var invites = db.Invites.AsNoTracking();
        if (!IsAdmin)
        {
            var managed = await GetManagedLeagueIdsAsync(cancellationToken);
            invites = invites.Where(i => i.LeagueId != null && managed.Contains(i.LeagueId.Value));
        }

        var rows = await (
                from i in invites
                join l in db.Leagues on i.LeagueId equals (int?)l.Id into leagueJoin
                from l in leagueJoin.DefaultIfEmpty()
                join c in db.Players on i.CreatedByUserId equals c.UserId into creatorJoin
                from c in creatorJoin.DefaultIfEmpty()
                join u in db.Players on i.UsedByUserId equals u.UserId into usedJoin
                from u in usedJoin.DefaultIfEmpty()
                orderby i.CreatedAt descending
                select new
                {
                    i.Id,
                    i.LeagueId,
                    LeagueName = l == null ? null : l.Name,
                    i.CreatedByUserId,
                    CreatedByName = c == null ? null : c.DisplayName,
                    i.CreatedAt,
                    i.ExpiresAt,
                    i.UsedAt,
                    UsedByName = u == null ? null : u.DisplayName
                })
            .Take(200)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        return rows.Select(r => new InviteSummary(
                r.Id,
                r.LeagueId,
                r.LeagueName,
                r.CreatedByUserId == InviteCodes.SystemCreator ? "System (first run)" : r.CreatedByName ?? "Unknown",
                r.CreatedAt,
                r.ExpiresAt,
                r.UsedAt,
                r.UsedByName,
                r.UsedAt is not null ? "Used" : r.ExpiresAt <= now ? "Expired" : "Active"))
            .ToList();
    }

    /// <summary>Revokes an unused invite by expiring it now. Used invites can't be revoked.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Revoke(int id, CancellationToken cancellationToken)
    {
        var invite = await db.Invites.FindAsync([id], cancellationToken);
        if (invite is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Invite not found.");
        }

        var allowed = IsAdmin
            || (invite.LeagueId is int leagueId && (await GetManagedLeagueIdsAsync(cancellationToken)).Contains(leagueId));
        if (!allowed)
        {
            return Forbid();
        }

        if (invite.UsedAt is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite has already been used.");
        }

        var now = DateTime.UtcNow;
        if (invite.ExpiresAt > now)
        {
            invite.ExpiresAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }
        return NoContent();
    }

    private Task<List<int>> GetManagedLeagueIdsAsync(CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User)!;
        return db.LeagueMembers
            .Where(m => m.Player.UserId == userId && m.Role == MemberRole.Manager)
            .Select(m => m.LeagueId)
            .ToListAsync(cancellationToken);
    }
}
