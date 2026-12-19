using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;
using LeagueApi.Domain;

namespace LeagueApi.Services;

/// <summary>
/// At the start of a phase every player is asked to upload a before photo first.
/// The request is an action notification (type BeforePhotoRequested) that stays in the bell until the before photo
/// is uploaded. The database allows only one open request per player per phase (UX_Notifications_OpenBeforePhoto).
/// Leagues without phases have no painting, so nobody in them is asked.
/// </summary>
public class BeforePhotoRequests(LeagueDbContext db)
{
    /// <summary>
    /// Makes sure every player in every active phase who has no before photo has been asked for one, and clears
    /// requests that are done (photo uploaded) or out of date (phase no longer active). Safe to run any number of times.
    /// Returns how many requests were created.
    /// </summary>
    public async Task<int> SyncAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var activePhases = await db.LeaguePhases.Where(p => p.Status == PhaseStatus.Active && p.League.UsesPhases).ToListAsync(ct);
        var activeIds = activePhases.Select(p => p.Id).ToList();
        var leagueIds = activePhases.Select(p => p.LeagueId).Distinct().ToList();

        var members = await db.LeagueMembers.Where(m => leagueIds.Contains(m.LeagueId)).ToListAsync(ct);
        var withBefore = (await db.PaintSubmissions
                .Where(s => activeIds.Contains(s.PhaseId) && s.BeforePhotoId != null)
                .Select(s => new { s.PhaseId, s.PlayerId })
                .ToListAsync(ct))
            .Select(s => (s.PhaseId, s.PlayerId))
            .ToHashSet();
        var requests = await db.Notifications.Where(n => n.Type == NotificationTypes.BeforePhotoRequested).ToListAsync(ct);

        // Clear requests that are done or no longer apply.
        foreach (var r in requests.Where(r => r.ResolvedAt is null))
        {
            var phaseActive = r.PhaseId is int pid && activeIds.Contains(pid);
            if (!phaseActive || withBefore.Contains((r.PhaseId!.Value, r.RecipientPlayerId))) r.ResolvedAt = now;
        }

        // Ask everyone who hasn't been asked yet for this phase (never twice, even after a request was cleared).
        var asked = requests.Where(r => r.PhaseId is not null).Select(r => (r.PhaseId!.Value, r.RecipientPlayerId)).ToHashSet();
        var created = 0;
        foreach (var phase in activePhases)
        {
            foreach (var member in members.Where(m => m.LeagueId == phase.LeagueId))
            {
                var key = (phase.Id, member.PlayerId);
                if (withBefore.Contains(key) || asked.Contains(key)) continue;
                db.Notifications.Add(NewRequest(phase, member.PlayerId, now));
                created++;
            }
        }

        await db.SaveChangesAsync(ct);
        return created;
    }

    /// <summary>Clears the player's request for this phase (called right after they upload the before photo).</summary>
    public async Task ResolveAsync(int playerId, int phaseId, CancellationToken ct)
    {
        var open = await db.Notifications
            .Where(n => n.Type == NotificationTypes.BeforePhotoRequested && n.RecipientPlayerId == playerId && n.PhaseId == phaseId && n.ResolvedAt == null)
            .ToListAsync(ct);
        foreach (var n in open) n.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static Notification NewRequest(LeaguePhase phase, int playerId, DateTime now) => new()
    {
        RecipientPlayerId = playerId,
        LeagueId = phase.LeagueId,
        PhaseId = phase.Id,
        Type = NotificationTypes.BeforePhotoRequested,
        Message = $"{phase.Name} ({phase.PointsLimit} pts) has started. Upload a before photo of your army first: "
                  + "you'll need it before you can add your after photo at the end of the phase.",
        ActionRequired = true,
        CreatedAt = now
    };
}
