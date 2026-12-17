using LeagueApi.Services;

namespace LeagueApi.Tests;

/// <summary>
/// A league created from New York with 7-day rounds starting Sat Dec 12 2026: round deadlines are 11:59 PM local,
/// which is 04:59 UTC the next morning. Phase 1 has rounds ending Dec 18, 25, Jan 1 and Jan 8; phase 2 follows on.
/// </summary>
public class LeagueScheduleTests
{
    private static DateTime Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static readonly List<(DateTime FirstDeadline, DateTime LastDeadline)> Phases =
    [
        (Utc(2026, 12, 19, 4, 59), Utc(2027, 1, 9, 4, 59)),
        (Utc(2027, 1, 16, 4, 59), Utc(2027, 2, 6, 4, 59)),
    ];

    private static int At(DateTime now) => LeagueSchedule.CurrentPhase(Phases, roundLengthDays: 7, now);

    [Fact]
    public void Not_started_before_midnight_on_the_start_date() =>
        Assert.Equal(-1, At(Utc(2026, 12, 12, 4, 59)));

    [Fact]
    public void Phase_1_from_midnight_on_the_start_date() =>
        Assert.Equal(0, At(Utc(2026, 12, 12, 5, 0)));

    [Fact]
    public void A_phase_runs_until_its_last_deadline_inclusive() =>
        Assert.Equal(0, At(Utc(2027, 1, 9, 4, 59)));

    [Fact]
    public void The_next_phase_starts_straight_after() =>
        Assert.Equal(1, At(Utc(2027, 1, 9, 5, 0)));

    [Fact]
    public void Past_the_last_deadline_the_league_is_over() =>
        Assert.Equal(Phases.Count, At(Utc(2027, 2, 6, 5, 0)));
}
