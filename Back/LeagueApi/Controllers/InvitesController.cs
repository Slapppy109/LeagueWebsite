using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// Invites. Admins can invite to any league or to no league; league managers can invite to the leagues they manage
/// and see, revoke and replace ("New link") those leagues' invites. Two kinds:
/// - link invites: a code sent by text/email/Discord. New players sign up with it (POST /api/auth/register); players who
///   already have an account accept it while signed in (POST /api/invites/accept). GET /api/invites/preview shows the page.
/// - direct invites: sent to an existing player (InvitedPlayerId). They answer from the bell or My leagues
///   (GET /api/me/invites, POST /api/invites/{id}/accept or /decline).
/// </summary>
[ApiController]
[Route("api/invites")]
public class InvitesController(
    LeagueDbContext db, UserManager<IdentityUser> userManager, CurrentPlayer currentPlayer, LeagueInvites leagueInvites,
    MatchPairing pairing)
    : ControllerBase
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
        var denied = await CheckCanInviteAsync(request.LeagueId, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }

        string? invitedName = null;
        if (request.InvitedPlayerId is int invitedId)
        {
            if (request.LeagueId is not int lid)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Pick a league to invite the player to.");
            }
            var candidates = await CandidatesAsync(lid, cancellationToken);
            var candidate = candidates.FirstOrDefault(c => c.PlayerId == invitedId);
            if (candidate is null)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "That player can't be invited: they're already in the league, already have a waiting invite, or don't share a league with you.");
            }
            invitedName = candidate.DisplayName;
        }

        var invite = NewInvite(request.LeagueId, CleanNote(request.Note), request.ExpiresInDays, out var code);
        invite.InvitedPlayerId = request.InvitedPlayerId;
        db.Invites.Add(invite);
        await db.SaveChangesAsync(cancellationToken);

        if (invite.InvitedPlayerId is not null)
        {
            await leagueInvites.NotifyInvitedAsync(invite, cancellationToken);
            return new CreatedInvite(invite.Id, null, invite.LeagueId, invite.Note, invite.ExpiresAt, invite.InvitedPlayerId, invitedName);
        }
        return new CreatedInvite(invite.Id, code, invite.LeagueId, invite.Note, invite.ExpiresAt);
    }

    /// <summary>
    /// Players with an account who could be invited straight to this league: everyone in your other leagues (admins:
    /// every player) who isn't in it yet and has no waiting invite to it.
    /// </summary>
    [HttpGet("candidates")]
    public async Task<ActionResult<List<InviteCandidate>>> Candidates([FromQuery] int leagueId, CancellationToken cancellationToken)
    {
        var denied = await CheckCanInviteAsync(leagueId, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }
        return await CandidatesAsync(leagueId, cancellationToken);
    }

    /// <summary>
    /// Most recent 200 invites the current user can see, newest first. Pass leagueId to see one league's invites
    /// (admins can pass 0 for invites that join no league).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<InviteSummary>>> List([FromQuery] int? leagueId, CancellationToken cancellationToken)
    {
        var invites = db.Invites.AsNoTracking();
        if (!IsAdmin)
        {
            // Invites with no league (leagueId=0) are admins' only, like creating them.
            var managed = await GetManagedLeagueIdsAsync(cancellationToken);
            if (managed.Count == 0 || leagueId == 0 || (leagueId is int id && !managed.Contains(id)))
            {
                return Forbid();
            }
            invites = invites.Where(i => i.LeagueId != null && managed.Contains(i.LeagueId.Value));
        }
        if (leagueId == 0)
        {
            invites = invites.Where(i => i.LeagueId == null);
        }
        else if (leagueId is int id)
        {
            invites = invites.Where(i => i.LeagueId == id);
        }

        var rows = await (
                from i in invites
                join l in db.Leagues on i.LeagueId equals (int?)l.Id into leagueJoin
                from l in leagueJoin.DefaultIfEmpty()
                join c in db.Players on i.CreatedByUserId equals c.UserId into creatorJoin
                from c in creatorJoin.DefaultIfEmpty()
                join u in db.Players on i.UsedByUserId equals u.UserId into usedJoin
                from u in usedJoin.DefaultIfEmpty()
                join p in db.Players on i.InvitedPlayerId equals (int?)p.Id into invitedJoin
                from p in invitedJoin.DefaultIfEmpty()
                orderby i.CreatedAt descending, i.Id descending
                select new
                {
                    Invite = i,
                    LeagueName = l == null ? null : l.Name,
                    CreatedByName = c == null ? null : c.DisplayName,
                    UsedByName = u == null ? null : u.DisplayName,
                    UsedByPlayerId = u == null ? (int?)null : u.Id,
                    InvitedPlayerName = p == null ? null : p.DisplayName
                })
            .Take(200)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        return rows.Select(r =>
            {
                var i = r.Invite;
                var status = LeagueInvites.StatusOf(i, now);
                return new InviteSummary(
                    i.Id,
                    i.LeagueId,
                    r.LeagueName,
                    i.Note,
                    i.CreatedByUserId == InviteCodes.SystemCreator ? "System (first run)" : r.CreatedByName ?? "Unknown",
                    i.CreatedAt,
                    i.ExpiresAt,
                    i.UsedAt,
                    r.UsedByName,
                    r.UsedByPlayerId,
                    i.RevokedAt,
                    i.ReplacedByInviteId,
                    i.InvitedPlayerId,
                    r.InvitedPlayerName,
                    i.DeclinedAt,
                    status,
                    CanRegenerate: status != InviteStatus.Accepted && i.ReplacedByInviteId is null
                        && i.CreatedByUserId != InviteCodes.SystemCreator && i.InvitedPlayerId is null,
                    CanRevoke: status == InviteStatus.Pending);
            })
            .ToList();
    }

    /// <summary>Revokes an unused invite: the link stops working and the invite shows as Revoked.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Revoke(int id, CancellationToken cancellationToken)
    {
        var (invite, denied) = await FindManagedInviteAsync(id, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }
        if (invite!.UsedAt is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite has already been used.");
        }
        if (invite.RevokedAt is not null || invite.DeclinedAt is not null)
        {
            return NoContent();
        }

        // UsedAt == null: if someone signs up with the code at the same moment, the sign-up wins.
        var now = DateTime.UtcNow;
        var changed = await db.Invites
            .Where(i => i.Id == id && i.UsedAt == null && i.RevokedAt == null && i.DeclinedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), cancellationToken);
        await leagueInvites.ResolveAsync(id, now, cancellationToken); // a direct invite leaves the player's bell
        return changed == 0 && await db.Invites.AnyAsync(i => i.Id == id && i.UsedAt != null, cancellationToken)
            ? Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite has already been used.")
            : NoContent();
    }

    /// <summary>
    /// "New link": cancels the old invite (it shows as "Replaced by a new link") and creates a new one for the same
    /// league and note that expires in 7 days. The new code is returned once, like a newly created invite.
    /// </summary>
    [HttpPost("{id:int}/regenerate")]
    public async Task<ActionResult<CreatedInvite>> Regenerate(int id, CancellationToken cancellationToken)
    {
        var (old, denied) = await FindManagedInviteAsync(id, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }
        if (old!.UsedAt is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite has already been used.");
        }
        if (old.ReplacedByInviteId is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite has already been replaced by a newer link.");
        }
        if (old.InvitedPlayerId is not null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite was sent to a player, not as a link. Send them a new invite instead.");
        }
        if (old.CreatedByUserId == InviteCodes.SystemCreator)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "The first-run invite can't be replaced.");
        }
        // Inviting to that league must still be allowed (e.g. the user is still its manager).
        denied = await CheckCanInviteAsync(old.LeagueId, cancellationToken);
        if (denied is not null)
        {
            return denied;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var invite = NewInvite(old.LeagueId, old.Note, InviteRules.RegeneratedLinkDays, out var code);
        db.Invites.Add(invite);
        await db.SaveChangesAsync(cancellationToken);

        // Only replace it if nobody used or replaced it in the meantime.
        var now = DateTime.UtcNow;
        var changed = await db.Invites
            .Where(i => i.Id == id && i.UsedAt == null && i.DeclinedAt == null && i.ReplacedByInviteId == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.RevokedAt, i => i.RevokedAt ?? now)
                .SetProperty(i => i.ReplacedByInviteId, invite.Id), cancellationToken);
        if (changed == 0)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite was used or replaced just now.");
        }
        await transaction.CommitAsync(cancellationToken);

        return new CreatedInvite(invite.Id, code, invite.LeagueId, invite.Note, invite.ExpiresAt);
    }

    // ---------- For the person who received the invite ----------

    /// <summary>
    /// What the page an invite link opens shows: the league, who sent it, when it expires, or why it no longer works.
    /// Anyone can call it (rate-limited like sign-up). Signed in, it also says who you are and whether you're
    /// already in the league.
    /// </summary>
    [HttpGet("preview")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.InvitePreview)]
    public async Task<ActionResult<InvitePreview>> Preview([FromQuery] string? code, CancellationToken cancellationToken)
    {
        var notFound = new InvitePreview("NotFound", null, null, null, null, false, null, false);
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            return notFound;
        }
        var hash = InviteCodes.Hash(code);
        var invite = await db.Invites.AsNoTracking().SingleOrDefaultAsync(i => i.CodeHash == hash, cancellationToken);
        if (invite is null || invite.InvitedPlayerId is not null) // a direct invite's code is never shown to anyone
        {
            return notFound;
        }

        var now = DateTime.UtcNow;
        var status = LeagueInvites.StatusOf(invite, now) switch
        {
            InviteStatus.Pending => "Valid",
            InviteStatus.Accepted => "Used",
            InviteStatus.Expired => "Expired",
            _ => "Revoked"
        };
        var league = invite.LeagueId is int leagueId ? await leagueInvites.LeagueInfoAsync(leagueId, cancellationToken) : null;
        var (inviter, role) = await leagueInvites.InviterAsync(invite, cancellationToken);

        InviteSignedInAs? signedInAs = null;
        var alreadyMember = false;
        var me = await currentPlayer.GetIdAsync(User, cancellationToken);
        if (me is int playerId)
        {
            var player = await db.Players.AsNoTracking().SingleAsync(p => p.Id == playerId, cancellationToken);
            var email = (await userManager.GetUserAsync(User))?.Email ?? "";
            var leagues = await db.LeagueMembers.AsNoTracking().Where(m => m.PlayerId == playerId)
                .Select(m => new { m.LeagueId, m.League.Name }).ToListAsync(cancellationToken);
            alreadyMember = invite.LeagueId is int lid && leagues.Any(l => l.LeagueId == lid);
            signedInAs = new InviteSignedInAs(player.DisplayName, email,
                leagues.Where(l => l.LeagueId != invite.LeagueId).Select(l => l.Name).OrderBy(n => n).ToList());
        }

        return new InvitePreview(status, league, inviter, role, invite.ExpiresAt, invite.LeagueId is null, signedInAs, alreadyMember);
    }

    /// <summary>
    /// A signed-in player joins the league of a link invite (the "Sign in to accept" page). If they're already in
    /// that league the invite is left unused (409, so it can be passed on).
    /// </summary>
    [HttpPost("accept")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<JoinedLeague>> AcceptByCode(AcceptInviteRequest request, CancellationToken cancellationToken)
    {
        var me = await currentPlayer.GetIdAsync(User, cancellationToken);
        if (me is null)
        {
            return Forbid();
        }
        var hash = InviteCodes.Hash(request.Code);
        var invite = await db.Invites.AsNoTracking().SingleOrDefaultAsync(i => i.CodeHash == hash, cancellationToken);
        if (invite is null || invite.InvitedPlayerId is not null
            || LeagueInvites.StatusOf(invite, DateTime.UtcNow) != InviteStatus.Pending)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "This invite code is invalid, already used, revoked or expired.");
        }
        return await JoinFromInviteAsync(invite, me.Value, cancellationToken);
    }

    /// <summary>Direct invites waiting for the signed-in player, newest first (the My leagues banner).</summary>
    [HttpGet("/api/me/invites")]
    public async Task<ActionResult<List<InviteForMe>>> MyInvites(CancellationToken cancellationToken)
    {
        var me = await currentPlayer.GetIdAsync(User, cancellationToken);
        if (me is null)
        {
            return new List<InviteForMe>();
        }
        var now = DateTime.UtcNow;
        var invites = await db.Invites.AsNoTracking()
            .Where(i => i.InvitedPlayerId == me && i.UsedAt == null && i.RevokedAt == null && i.DeclinedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

        var result = new List<InviteForMe>();
        foreach (var invite in invites)
        {
            var league = await leagueInvites.LeagueInfoAsync(invite.LeagueId!.Value, cancellationToken);
            if (league is null) continue;
            var (inviter, _) = await leagueInvites.InviterAsync(invite, cancellationToken);
            result.Add(new InviteForMe(invite.Id, league, inviter, invite.CreatedAt, invite.ExpiresAt));
        }
        return result;
    }

    /// <summary>Join league: only the player a direct invite was sent to.</summary>
    [HttpPost("{id:int}/accept")]
    public async Task<ActionResult<JoinedLeague>> Accept(int id, CancellationToken cancellationToken)
    {
        var (invite, error) = await FindMyInviteAsync(id, cancellationToken);
        return error ?? await JoinFromInviteAsync(invite!, invite!.InvitedPlayerId!.Value, cancellationToken);
    }

    /// <summary>Decline: only the player a direct invite was sent to. The manager sees it as Declined.</summary>
    [HttpPost("{id:int}/decline")]
    public async Task<IActionResult> Decline(int id, CancellationToken cancellationToken)
    {
        var (invite, error) = await FindMyInviteAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }
        var now = DateTime.UtcNow;
        var changed = await db.Invites
            .Where(i => i.Id == id && i.UsedAt == null && i.RevokedAt == null && i.DeclinedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.DeclinedAt, now), cancellationToken);
        if (changed == 0)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite was answered or cancelled just now.");
        }
        await leagueInvites.ResolveAsync(id, now, cancellationToken);
        var name = await db.Players.Where(p => p.Id == invite!.InvitedPlayerId).Select(p => p.DisplayName).SingleAsync(cancellationToken);
        await leagueInvites.NotifyCreatorAsync(invite!, LeagueInvites.DeclinedType,
            $"{name} declined your invite to {await leagueInvites.LeagueNameAsync(invite!.LeagueId!.Value, cancellationToken)}.", cancellationToken);
        return NoContent();
    }

    /// <summary>A waiting direct invite addressed to the signed-in player; anyone else's answers 404.</summary>
    private async Task<(Invite? Invite, ActionResult? Error)> FindMyInviteAsync(int id, CancellationToken cancellationToken)
    {
        var me = await currentPlayer.GetIdAsync(User, cancellationToken);
        var invite = me is null ? null : await db.Invites.AsNoTracking()
            .SingleOrDefaultAsync(i => i.Id == id && i.InvitedPlayerId == me, cancellationToken);
        if (invite is null)
        {
            return (null, Problem(statusCode: StatusCodes.Status404NotFound, title: "Invite not found."));
        }
        var status = LeagueInvites.StatusOf(invite, DateTime.UtcNow);
        if (status != InviteStatus.Pending)
        {
            await leagueInvites.ResolveAsync(id, DateTime.UtcNow, cancellationToken);
            return (null, Problem(statusCode: StatusCodes.Status409Conflict, title: status switch
            {
                InviteStatus.Expired => "This invite has expired. Ask the league manager for a new one.",
                InviteStatus.Revoked => "The league manager cancelled this invite.",
                _ => "You've already answered this invite."
            }));
        }
        return (invite, null);
    }

    private async Task<ActionResult<JoinedLeague>> JoinFromInviteAsync(Invite invite, int playerId, CancellationToken cancellationToken)
    {
        if (invite.LeagueId is not int leagueId)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "This invite is for creating a new account and doesn't join a league.");
        }
        if (await db.LeagueMembers.AnyAsync(m => m.LeagueId == leagueId && m.PlayerId == playerId, cancellationToken))
        {
            if (invite.InvitedPlayerId is not null)
            {
                await leagueInvites.ResolveAsync(invite.Id, DateTime.UtcNow, cancellationToken);
            }
            return Problem(statusCode: StatusCodes.Status409Conflict, type: "already-member",
                title: "You're already in this league, so the invite wasn't used.");
        }

        var userId = userManager.GetUserId(User)!;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await leagueInvites.JoinAsync(invite, playerId, userId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This invite was used or cancelled just now.");
        }
        await transaction.CommitAsync(cancellationToken);
        await pairing.RedrawForNewMemberAsync(leagueId, cancellationToken);
        return new JoinedLeague(leagueId, await leagueInvites.LeagueNameAsync(leagueId, cancellationToken));
    }

    private async Task<List<InviteCandidate>> CandidatesAsync(int leagueId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var inLeague = db.LeagueMembers.Where(m => m.LeagueId == leagueId).Select(m => m.PlayerId);
        var waiting = db.Invites.Where(i => i.LeagueId == leagueId && i.InvitedPlayerId != null && i.UsedAt == null
                && i.RevokedAt == null && i.DeclinedAt == null && i.ExpiresAt > now)
            .Select(i => i.InvitedPlayerId!.Value);

        // Who you know: members of the leagues you're in. Admins can pick anyone. Never deleted accounts.
        var userId = userManager.GetUserId(User)!;
        var myLeagues = db.LeagueMembers.Where(m => m.Player.UserId == userId).Select(m => m.LeagueId);
        var rows = await db.LeagueMembers.AsNoTracking()
            .Where(m => (IsAdmin || myLeagues.Contains(m.LeagueId)) && m.Player.UserId != userId && m.Player.DeletedAt == null
                        && !inLeague.Contains(m.PlayerId) && !waiting.Contains(m.PlayerId))
            .Select(m => new { m.PlayerId, m.Player.DisplayName, LeagueName = m.League.Name })
            .ToListAsync(cancellationToken);
        if (IsAdmin)
        {
            var known = rows.Select(r => r.PlayerId).ToHashSet();
            var others = await db.Players.AsNoTracking()
                .Where(p => p.UserId != userId && p.DeletedAt == null && !inLeague.Contains(p.Id) && !waiting.Contains(p.Id) && !known.Contains(p.Id))
                .Select(p => new { PlayerId = p.Id, p.DisplayName, LeagueName = "" })
                .ToListAsync(cancellationToken);
            rows.AddRange(others);
        }

        return rows.GroupBy(r => new { r.PlayerId, r.DisplayName })
            .Select(g => new InviteCandidate(g.Key.PlayerId, g.Key.DisplayName,
                string.Join(", ", g.Select(r => r.LeagueName).Where(n => n != "").Distinct().OrderBy(n => n))))
            .OrderBy(c => c.DisplayName)
            .ToList();
    }

    private static string? CleanNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private Invite NewInvite(int? leagueId, string? note, int expiresInDays, out string code)
    {
        var now = DateTime.UtcNow;
        code = InviteCodes.Generate();
        return new Invite
        {
            CodeHash = InviteCodes.Hash(code),
            LeagueId = leagueId,
            Note = note,
            CreatedByUserId = userManager.GetUserId(User)!,
            CreatedAt = now,
            ExpiresAt = now.AddDays(expiresInDays)
        };
    }

    /// <summary>Null when the current user may create invites for this league (null league = admins only).</summary>
    private async Task<ActionResult?> CheckCanInviteAsync(int? leagueId, CancellationToken cancellationToken)
    {
        if (leagueId is int id)
        {
            if (!await db.Leagues.AnyAsync(l => l.Id == id, cancellationToken))
            {
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "League not found.");
            }
            if (!IsAdmin && !(await GetManagedLeagueIdsAsync(cancellationToken)).Contains(id))
            {
                return Forbid();
            }
            return null;
        }
        return IsAdmin ? null : Forbid();
    }

    /// <summary>Loads an invite the current user manages: admins all, managers their leagues' invites.</summary>
    private async Task<(Invite? Invite, ActionResult? Denied)> FindManagedInviteAsync(int id, CancellationToken cancellationToken)
    {
        var invite = await db.Invites.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (invite is null)
        {
            return (null, Problem(statusCode: StatusCodes.Status404NotFound, title: "Invite not found."));
        }
        var allowed = IsAdmin
            || (invite.LeagueId is int leagueId && (await GetManagedLeagueIdsAsync(cancellationToken)).Contains(leagueId));
        return allowed ? (invite, null) : (null, Forbid());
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
