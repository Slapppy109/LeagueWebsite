using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LeagueApi.Domain;

namespace LeagueApi.Controllers;

/// <summary>
/// The signed-in player's notification bell. Only your own notifications are ever returned or changed.
/// - Action notifications (confirm a result, a no-show reported against you) leave the list when the match is
///   confirmed or disputed — that happens through /api/matches/{id}/confirm and /dispute, or the 48-hour auto-confirm.
/// - A league invite (LeagueInviteReceived) leaves the list when you join or decline
///   (POST /api/invites/{inviteId}/accept or /decline), or when the invite is cancelled or expires.
/// - Other notifications leave the list when you mark them as read.
/// </summary>
[ApiController]
[Route("api/notifications")]
public class NotificationsController(LeagueDbContext db, CurrentPlayer currentPlayer, LeagueInvites leagueInvites) : ControllerBase
{
    /// <summary>Types the player answers by confirming or disputing the match.</summary>
    private static readonly HashSet<string> MatchAnswerTypes = [NotificationTypes.MatchConfirmationRequested, NotificationTypes.MatchNoShowReported];

    /// <summary>Action types the player may decline. Match confirmations can't be ignored (the opponent is waiting).</summary>
    private static readonly HashSet<string> IgnorableTypes = [NotificationTypes.BeforePhotoRequested];

    [HttpGet]
    public async Task<ActionResult<NotificationList>> List(CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return new NotificationList(0, 0, false, []);

        var open = await LoadOpenAsync(me.Value, ct);
        var leagueIds = open.Select(n => n.LeagueId).Distinct().ToList();
        var leagues = await db.Leagues.AsNoTracking().Where(l => leagueIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var matchIds = open.Where(n => n.MatchId is not null).Select(n => n.MatchId!.Value).Distinct().ToList();
        var matches = await db.Matches.AsNoTracking().Where(m => matchIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);

        var items = open
            .OrderByDescending(n => n.ActionRequired)
            .ThenByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Select(n =>
            {
                var match = n.MatchId is int id ? matches.GetValueOrDefault(id) : null;
                var answerable = n.ActionRequired && MatchAnswerTypes.Contains(n.Type) && match is not null
                                 && match.ConfirmedAt is null && match.Status != MatchStatus.Disputed && match.SubmittedBy != me;
                var autoConfirmsAt = n.Type == NotificationTypes.MatchNoShowReported && match?.SubmittedAt is DateTime submitted
                    ? submitted + MatchWorkflow.NoShowAutoConfirmAfter
                    : (DateTime?)null;
                return new NotificationItem(
                    n.Id, n.Type, n.ActionRequired ? "Action" : "Read", TitleFor(n.Type), n.Message,
                    n.LeagueId, leagues.GetValueOrDefault(n.LeagueId, ""), n.MatchId, n.PhaseId,
                    n.CreatedAt, autoConfirmsAt,
                    CanConfirm: answerable, CanDispute: answerable,
                    UploadBeforePhoto: n.Type == NotificationTypes.BeforePhotoRequested && n.ActionRequired,
                    CanIgnore: IgnorableTypes.Contains(n.Type),
                    InviteId: n.InviteId,
                    CanAnswerInvite: n.Type == NotificationTypes.LeagueInviteReceived && n.ActionRequired);
            })
            .ToList();

        var actions = items.Count(i => i.Kind == "Action");
        return new NotificationList(actions, items.Count - actions, items.Count > 0, items);
    }

    [HttpGet("count")]
    public async Task<ActionResult<NotificationCount>> Count(CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return new NotificationCount(0, 0, false);
        var open = await LoadOpenAsync(me.Value, ct);
        var actions = open.Count(n => n.ActionRequired);
        return new NotificationCount(actions, open.Count - actions, open.Count > 0);
    }

    /// <summary>Marks an informational notification as read, which removes it from the dropdown.</summary>
    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return Forbid();

        // Someone else's notification answers 404, the same as a missing one.
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientPlayerId == me, ct);
        if (notification is null) return NotFound();
        if (notification.ActionRequired && notification.ResolvedAt is null)
            return Problem(
                detail: notification.Type == NotificationTypes.BeforePhotoRequested
                    ? "This one clears when you upload your before photo, or choose Ignore."
                    : notification.Type == NotificationTypes.LeagueInviteReceived
                        ? "This one clears when you join the league or decline the invite."
                        : "This one needs an action: confirm or dispute the match.",
                statusCode: StatusCodes.Status409Conflict);

        notification.ReadAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Clears an action the player has decided not to do (only types in IgnorableTypes, e.g. the before-photo request).
    /// The player isn't asked again for that phase, and can still upload a before photo from their Painting tab.
    /// </summary>
    [HttpPost("{id:int}/ignore")]
    public async Task<IActionResult> Ignore(int id, CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return Forbid();

        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientPlayerId == me, ct);
        if (notification is null) return NotFound();
        if (!IgnorableTypes.Contains(notification.Type))
            return Problem(detail: "This notification can't be ignored.", statusCode: StatusCodes.Status409Conflict);

        var now = DateTime.UtcNow;
        notification.ResolvedAt ??= now;
        notification.ReadAt ??= now;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Still in the dropdown: action items not yet resolved, and other items not yet read. An invite that expired (or
    /// was otherwise closed) since its notification was sent is resolved here, so it drops out.
    /// </summary>
    private async Task<List<Notification>> LoadOpenAsync(int playerId, CancellationToken ct)
    {
        var open = await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientPlayerId == playerId
                        && ((n.ActionRequired && n.ResolvedAt == null) || (!n.ActionRequired && n.ReadAt == null)))
            .ToListAsync(ct);

        var inviteIds = open.Where(n => n.Type == NotificationTypes.LeagueInviteReceived && n.InviteId is not null)
            .Select(n => n.InviteId!.Value).ToList();
        if (inviteIds.Count == 0) return open;

        var now = DateTime.UtcNow;
        var closed = (await db.Invites.AsNoTracking().Where(i => inviteIds.Contains(i.Id)).ToListAsync(ct))
            .Where(i => LeagueInvites.StatusOf(i, now) != InviteStatus.Pending)
            .Select(i => i.Id)
            .ToHashSet();
        foreach (var id in closed)
        {
            await leagueInvites.ResolveAsync(id, now, ct);
        }
        return open.Where(n => !(n.Type == NotificationTypes.LeagueInviteReceived && n.InviteId is int id && closed.Contains(id))).ToList();
    }

    private static string TitleFor(string type) => type switch
    {
        NotificationTypes.MatchConfirmationRequested => "Confirm your game",
        NotificationTypes.MatchNoShowReported => "No-show reported",
        NotificationTypes.MatchConfirmed => "Result confirmed",
        NotificationTypes.MatchDisputed => "Result disputed",
        NotificationTypes.MatchNoShowRecorded => "No-show recorded",
        NotificationTypes.MatchDisputeSettled => "Dispute settled",
        NotificationTypes.MatchNotPlayed => "Game not played",
        NotificationTypes.BeforePhotoRequested => "Upload your before photo",
        NotificationTypes.MatchScheduled => "New game",
        NotificationTypes.LeagueInviteReceived => "You're invited to a league",
        NotificationTypes.InviteAccepted => "Invite accepted",
        NotificationTypes.InviteDeclined => "Invite declined",
        NotificationTypes.PaintPointsAwarded => "Paint points awarded",
        NotificationTypes.PointsAdjusted => "Point adjustment",
        NotificationTypes.RulesUpdated => "Rules updated",
        _ => "Update"
    };
}
