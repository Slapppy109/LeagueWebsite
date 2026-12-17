using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Tells players about their next game in the bell (type MatchScheduled, a Read item) once its round has started.
/// Games drawn ahead (a round robin, MatchPairing) stay quiet until their round comes up, the same moment the Matches
/// page starts showing them; a game drawn into a round that has already started is announced on the next run.
/// <list type="bullet">
/// <item>Each player hears about each game once: the database allows one per player per game while it's unresolved
/// (UX_Notifications_PendingPerMatch), and a game already announced is never announced again.</item>
/// <item>Only games still to be played: Scheduled, no result submitted, in an active league and an active phase (the
/// Matches page doesn't show phases that haven't started), and in a round whose deadline hasn't passed. Cancelled
/// games (an account deleted) aren't announced. A round robin that runs on into the next phase waits for that phase
/// to start, which the league schedule does in the same run, just before.</item>
/// <item>Byes aren't announced: a bye has no game to point the notification at.</item>
/// </list>
/// Run every minute by BeforePhotoRequestService, after the league schedule.
/// </summary>
public class RoundStartNotices(LeagueDbContext db)
{
    public const string Type = "MatchScheduled";

    /// <summary>Announces every game whose round has started and that hasn't been announced. Returns how many were sent.</summary>
    public async Task<int> SyncAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var games = await db.Matches.AsNoTracking()
            .Where(m => m.Status == MatchStatus.Scheduled && m.SubmittedAt == null
                        && m.League.Status == LeagueStatus.Active && m.Phase.Status == PhaseStatus.Active)
            .Select(m => new
            {
                m.Id, m.LeagueId, m.PhaseId, m.RoundNumber, m.Player1Id, m.Player2Id, m.CreatedAt,
                m.Phase.PhaseNumber, m.League.UsesPhases, m.League.RoundLengthDays,
            })
            .ToListAsync(ct);
        if (games.Count == 0) return 0;

        var gameIds = games.Select(g => g.Id).ToList();
        var announced = (await db.Notifications
                .Where(n => n.Type == Type && n.MatchId != null && gameIds.Contains(n.MatchId.Value))
                .Select(n => new { MatchId = n.MatchId!.Value, n.RecipientPlayerId })
                .ToListAsync(ct))
            .Select(n => (n.MatchId, n.RecipientPlayerId))
            .ToHashSet();

        var phaseIds = games.Select(g => g.PhaseId).Distinct().ToList();
        var rounds = await db.PhaseRounds.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId))
            .ToDictionaryAsync(r => (r.PhaseId, r.RoundNumber), ct);
        var playerIds = games.SelectMany(g => new[] { g.Player1Id, g.Player2Id }).Distinct().ToList();
        var names = await db.Players.AsNoTracking().Where(p => playerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct);

        var sent = 0;
        foreach (var g in games)
        {
            var dates = rounds.GetValueOrDefault((g.PhaseId, g.RoundNumber));
            if (!HasStarted(dates?.StartsOn, dates?.PlayBy, g.RoundLengthDays, g.CreatedAt, now)) continue;

            var round = g.UsesPhases ? $"Phase {g.PhaseNumber}, round {g.RoundNumber}" : $"Round {g.RoundNumber}";
            foreach (var (player, opponent) in new[] { (g.Player1Id, g.Player2Id), (g.Player2Id, g.Player1Id) })
            {
                if (!announced.Add((g.Id, player))) continue;
                db.Notifications.Add(new Notification
                {
                    RecipientPlayerId = player,
                    LeagueId = g.LeagueId,
                    MatchId = g.Id,
                    PhaseId = g.PhaseId,
                    Type = Type,
                    Message = $"{round} has started: you play {names.GetValueOrDefault(opponent, "your opponent")}. "
                              + "The play-by date is on the Matches page.",
                    CreatedAt = now,
                });
                sent++;
            }
        }
        await db.SaveChangesAsync(ct);
        return sent;
    }

    /// <summary>
    /// Whether a game's round is under way at <paramref name="nowUtc"/> and not yet past its deadline. A round ends at
    /// 11:59 PM local time on its last day, so (as in LeagueSchedule) it began roundLengthDays earlier, at midnight.
    /// Without a length, its start date counts from midnight UTC; a round with no dates starts when its game is drawn.
    /// </summary>
    public static bool HasStarted(DateOnly? startsOn, DateTime? playBy, int? roundLengthDays, DateTime createdAt, DateTime nowUtc)
    {
        if (playBy is DateTime end && nowUtc > end) return false;
        return nowUtc >= StartOf(startsOn, playBy, roundLengthDays, createdAt);
    }

    /// <summary>When a round begins (UTC), by the rules above; <paramref name="createdAt"/> for a round with no dates.</summary>
    public static DateTime StartOf(DateOnly? startsOn, DateTime? playBy, int? roundLengthDays, DateTime createdAt) =>
        // shortcut: without a round length the start is midnight UTC (up to a day off local midnight); leagues made
        // with the Create league form all have one.
        playBy is DateTime deadline && roundLengthDays is int days ? deadline.AddDays(-days).AddMinutes(1)
            : startsOn is DateOnly day ? day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            : createdAt;
}
