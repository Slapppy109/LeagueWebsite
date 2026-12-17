using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Shared invite rules: an invite's status, joining a league from an invite, and the notifications that go with it.
/// Link invites are used by sign-up (new account) or POST /api/invites/accept (existing account, by code).
/// Direct invites (InvitedPlayerId set) are answered from the bell or My leagues: POST /api/invites/{id}/accept or /decline.
/// </summary>
public class LeagueInvites(LeagueDbContext db)
{
    public const string ReceivedType = "LeagueInviteReceived";
    public const string AcceptedType = "InviteAccepted";
    public const string DeclinedType = "InviteDeclined";

    public static InviteStatus StatusOf(Invite i, DateTime now) =>
        i.UsedAt is not null ? InviteStatus.Accepted
        : i.DeclinedAt is not null ? InviteStatus.Declined
        : i.RevokedAt is not null ? InviteStatus.Revoked
        : i.ExpiresAt <= now ? InviteStatus.Expired
        : InviteStatus.Pending;

    /// <summary>What the invite page and the My leagues banner show about the league.</summary>
    public async Task<InviteLeagueInfo?> LeagueInfoAsync(int leagueId, CancellationToken ct)
    {
        var league = await db.Leagues.AsNoTracking().SingleOrDefaultAsync(l => l.Id == leagueId, ct);
        if (league is null) return null;
        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId)
            .OrderBy(p => p.PhaseNumber).ToListAsync(ct);
        var current = phases.FirstOrDefault(p => p.Status == PhaseStatus.Active);
        var players = await db.LeagueMembers.CountAsync(m => m.LeagueId == leagueId, ct);
        return new InviteLeagueInfo(league.Id, league.Name, league.GameSystem, league.Status, players, league.StartDate,
            current?.PhaseNumber, phases.Count, current?.PointsLimit, league.StartingElo, league.UsesPhases);
    }

    /// <summary>"Marcus Vale" and "league manager" / "site admin" for the person who sent the invite.</summary>
    public async Task<(string Name, string Role)> InviterAsync(Invite invite, CancellationToken ct)
    {
        if (invite.CreatedByUserId == InviteCodes.SystemCreator) return ("The site", "site admin");
        var player = await db.Players.AsNoTracking().Where(p => p.UserId == invite.CreatedByUserId)
            .Select(p => new { p.Id, p.DisplayName }).SingleOrDefaultAsync(ct);
        if (player is null) return ("A league manager", "league manager");
        var isManager = invite.LeagueId is int leagueId && await db.LeagueMembers.AnyAsync(
            m => m.LeagueId == leagueId && m.PlayerId == player.Id && m.Role == MemberRole.Manager, ct);
        return (player.DisplayName, isManager ? "league manager" : "site admin");
    }

    /// <summary>
    /// Uses the invite for an existing player: claims it, adds them to its league at the starting Elo, clears the
    /// invite's bell item and tells whoever sent it. Call inside a transaction. False if someone else used, revoked or
    /// declined it a moment earlier.
    /// </summary>
    public async Task<bool> JoinAsync(Invite invite, int playerId, string userId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var claimed = await db.Invites
            .Where(i => i.Id == invite.Id && i.UsedAt == null && i.RevokedAt == null && i.DeclinedAt == null && i.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedAt, now).SetProperty(i => i.UsedByUserId, userId), ct);
        if (claimed == 0) return false;

        var leagueId = invite.LeagueId!.Value;
        var startingElo = await db.Leagues.Where(l => l.Id == leagueId).Select(l => l.StartingElo).SingleAsync(ct);
        db.LeagueMembers.Add(new LeagueMember { LeagueId = leagueId, PlayerId = playerId, CurrentElo = startingElo, JoinedAt = now });
        await db.SaveChangesAsync(ct);

        await ResolveAsync(invite.Id, now, ct);
        var name = await db.Players.Where(p => p.Id == playerId).Select(p => p.DisplayName).SingleAsync(ct);
        await NotifyCreatorAsync(invite, AcceptedType, $"{name} joined {await LeagueNameAsync(leagueId, ct)} with your invite.", ct);
        return true;
    }

    /// <summary>Sends a direct invite to the player's bell.</summary>
    public async Task NotifyInvitedAsync(Invite invite, CancellationToken ct)
    {
        var (inviter, _) = await InviterAsync(invite, ct);
        db.Notifications.Add(new Notification
        {
            RecipientPlayerId = invite.InvitedPlayerId!.Value,
            LeagueId = invite.LeagueId!.Value,
            Type = ReceivedType,
            Message = $"{inviter} invited you to {await LeagueNameAsync(invite.LeagueId.Value, ct)}.",
            InviteId = invite.Id,
            ActionRequired = true,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A read-only note for the manager who sent the invite (skipped for first-run and league-less invites).</summary>
    public async Task NotifyCreatorAsync(Invite invite, string type, string message, CancellationToken ct)
    {
        if (invite.LeagueId is not int leagueId) return;
        var creatorId = await db.Players.Where(p => p.UserId == invite.CreatedByUserId).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct);
        if (creatorId is null) return;
        db.Notifications.Add(new Notification
        {
            RecipientPlayerId = creatorId.Value, LeagueId = leagueId, Type = type, Message = message,
            InviteId = invite.Id, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Clears the "you're invited" bell item once the invite is answered, revoked or expired.</summary>
    public Task<int> ResolveAsync(int inviteId, DateTime now, CancellationToken ct) =>
        db.Notifications
            .Where(n => n.InviteId == inviteId && n.Type == ReceivedType && n.ResolvedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ResolvedAt, now).SetProperty(n => n.ReadAt, n => n.ReadAt ?? now), ct);

    public Task<string> LeagueNameAsync(int leagueId, CancellationToken ct) =>
        db.Leagues.Where(l => l.Id == leagueId).Select(l => l.Name).SingleAsync(ct);
}
