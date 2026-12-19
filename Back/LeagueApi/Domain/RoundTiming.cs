using LeagueApi.Data.Entities;

namespace LeagueApi.Domain;

/// <summary>
/// When a round begins. A round ends at 11:59 PM local time on its last day (PhaseRounds.PlayBy, in UTC), so it began
/// roundLengthDays earlier, at midnight local. Games drawn ahead (round robin) wait for their round: the Matches page,
/// Next up, entering results, pairing and the bell's "New game" notice all go by this.
/// </summary>
public static class RoundTiming
{
    /// <summary>Midnight local on the first day of a round that ends at <paramref name="deadline"/> (11:59 PM local).</summary>
    public static DateTime FirstMinute(DateTime deadline, int roundLengthDays) => deadline.AddDays(-roundLengthDays).AddMinutes(1);

    /// <summary>When a round begins (UTC); <paramref name="createdAt"/> (when its game was drawn) for a round with no dates.</summary>
    public static DateTime StartOf(DateOnly? startsOn, DateTime? playBy, int? roundLengthDays, DateTime createdAt) =>
        // shortcut: without a round length the start is midnight UTC (up to a day off local midnight); leagues made
        // with the Create league form all have one.
        playBy is DateTime deadline && roundLengthDays is int days ? FirstMinute(deadline, days)
            : startsOn is DateOnly day ? day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            : createdAt;

    /// <summary>The same, from a round's PhaseRounds row (null: the round has no row).</summary>
    public static DateTime StartOf(PhaseRound? dates, int? roundLengthDays, DateTime createdAt) =>
        StartOf(dates?.StartsOn, dates?.PlayBy, roundLengthDays, createdAt);

    /// <summary>Whether a round is under way at <paramref name="nowUtc"/>: started and not yet past its deadline.</summary>
    public static bool HasStarted(DateOnly? startsOn, DateTime? playBy, int? roundLengthDays, DateTime createdAt, DateTime nowUtc)
    {
        if (playBy is DateTime end && nowUtc > end) return false;
        return nowUtc >= StartOf(startsOn, playBy, roundLengthDays, createdAt);
    }
}
