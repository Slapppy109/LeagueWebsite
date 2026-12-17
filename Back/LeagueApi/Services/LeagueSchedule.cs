using LeagueApi.Data;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Keeps leagues made with the Create league form in step with their rounds: Draft until the first round starts,
/// then Active with each phase Active from its first round to its last round's "play by" deadline (the next phase
/// starts straight after), then Finished once the last deadline has passed. Run by BeforePhotoRequestService.
/// Leagues without RoundLengthDays (older ones, set up with SQL) or with a phase that has no rounds are left alone.
/// </summary>
public class LeagueSchedule(LeagueDbContext db)
{
    /// <summary>Updates league and phase statuses; returns how many changed.</summary>
    public async Task<int> SyncAsync(CancellationToken ct)
    {
        var leagues = await db.Leagues
            .Where(l => l.Status != LeagueStatus.Finished && l.RoundLengthDays != null)
            .Include(l => l.Phases)
            .ToListAsync(ct);
        if (leagues.Count == 0) return 0;

        var phaseIds = leagues.SelectMany(l => l.Phases).Select(p => p.Id).ToList();
        var deadlines = (await db.PhaseRounds
                .Where(r => phaseIds.Contains(r.PhaseId) && r.PlayBy != null)
                .Select(r => new { r.PhaseId, PlayBy = r.PlayBy!.Value })
                .ToListAsync(ct))
            .ToLookup(r => r.PhaseId, r => r.PlayBy);

        var now = DateTime.UtcNow;
        var changed = 0;
        foreach (var league in leagues)
        {
            var phases = league.Phases.OrderBy(p => p.PhaseNumber).ToList();
            if (phases.Count == 0 || phases.Any(p => !deadlines[p.Id].Any())) continue;

            var current = CurrentPhase(
                phases.Select(p => (deadlines[p.Id].Min(), deadlines[p.Id].Max())).ToList(),
                league.RoundLengthDays!.Value, now);

            var leagueStatus = current < 0 ? LeagueStatus.Draft
                : current < phases.Count ? LeagueStatus.Active
                : LeagueStatus.Finished;
            if (league.Status != leagueStatus)
            {
                league.Status = leagueStatus;
                changed++;
            }
            for (var i = 0; i < phases.Count; i++)
            {
                var status = i < current ? PhaseStatus.Finished : i == current ? PhaseStatus.Active : PhaseStatus.Upcoming;
                if (phases[i].Status == status) continue;
                phases[i].Status = status;
                changed++;
            }
        }
        await db.SaveChangesAsync(ct);
        return changed;
    }

    /// <summary>
    /// When each phase of a league ends (its last round's deadline, UTC), keyed by phase id. Paint uploads close then.
    /// Empty for leagues the schedule doesn't run: SQL-made leagues may not have all their rounds yet, so they end
    /// when a manager marks the phase Finished.
    /// </summary>
    public static async Task<Dictionary<int, DateTime>> PhaseEndsAsync(LeagueDbContext db, int leagueId, CancellationToken ct)
    {
        if (!await db.Leagues.AnyAsync(l => l.Id == leagueId && l.RoundLengthDays != null, ct)) return [];
        return (await db.PhaseRounds
                .Where(r => r.Phase.LeagueId == leagueId && r.PlayBy != null)
                .Select(r => new { r.PhaseId, PlayBy = r.PlayBy!.Value })
                .ToListAsync(ct))
            .GroupBy(r => r.PhaseId)
            .ToDictionary(g => g.Key, g => g.Max(r => r.PlayBy));
    }

    /// <summary>
    /// The phase running at <paramref name="now"/> (index into <paramref name="phases"/>, each given as its first and
    /// last round's deadline in UTC): -1 before the first round starts, phases.Count after the last deadline.
    /// </summary>
    public static int CurrentPhase(IReadOnlyList<(DateTime FirstDeadline, DateTime LastDeadline)> phases, int roundLengthDays, DateTime now)
    {
        // The first round ends at 11:59 PM local time on its last day, so it began roundLengthDays earlier, at midnight.
        // shortcut: a clock change during the first round puts the start an hour off; store the league's time zone if that matters.
        var start = phases[0].FirstDeadline.AddDays(-roundLengthDays).AddMinutes(1);
        if (now < start) return -1;
        for (var i = 0; i < phases.Count; i++)
        {
            if (now <= phases[i].LastDeadline) return i;
        }
        return phases.Count;
    }
}
