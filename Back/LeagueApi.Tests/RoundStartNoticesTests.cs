using LeagueApi.Domain;

namespace LeagueApi.Tests;

/// <summary>
/// When a round counts as started (RoundTiming), for the bell notice, the Matches page and entering results. A 14-day round from New York ending 11:59 PM Mon Jan 19:
/// PlayBy 04:59 UTC Jan 20, so it started at midnight local Tue Jan 6, which is 05:00 UTC.
/// </summary>
public class RoundStartNoticesTests
{
    private static DateTime Utc(int month, int day, int hour, int minute) => new(2027, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static readonly DateOnly StartsOn = new(2027, 1, 6);
    private static readonly DateTime PlayBy = Utc(1, 20, 4, 59);
    private static readonly DateTime DrawnLongAgo = new(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);

    private static bool Started(DateTime now, int? roundLengthDays = 14) =>
        RoundTiming.HasStarted(StartsOn, PlayBy, roundLengthDays, DrawnLongAgo, now);

    [Fact]
    public void A_drawn_ahead_round_stays_quiet_until_midnight_local_on_its_first_day() =>
        Assert.False(Started(Utc(1, 6, 4, 59)));

    [Fact]
    public void It_starts_at_midnight_local() =>
        Assert.True(Started(Utc(1, 6, 5, 0)));

    [Fact]
    public void Not_after_the_deadline() =>
        Assert.False(Started(Utc(1, 20, 5, 0)));

    [Fact]
    public void Without_a_round_length_the_start_date_counts_from_midnight_UTC()
    {
        Assert.False(Started(Utc(1, 5, 23, 59), roundLengthDays: null));
        Assert.True(Started(Utc(1, 6, 0, 0), roundLengthDays: null));
    }

    [Fact]
    public void A_round_with_no_dates_starts_when_its_game_is_drawn()
    {
        Assert.False(RoundTiming.HasStarted(null, null, null, DrawnLongAgo, DrawnLongAgo.AddMinutes(-1)));
        Assert.True(RoundTiming.HasStarted(null, null, null, DrawnLongAgo, DrawnLongAgo));
    }
}
