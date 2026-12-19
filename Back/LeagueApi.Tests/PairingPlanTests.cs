using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using LeagueApi.Services;

namespace LeagueApi.Tests;

/// <summary>Where a league's plan switches from round robin to Swiss (MatchPairing.SwissStart).</summary>
public class PairingPlanTests
{
    // The usual growth league: 500 / 1000 / 1500 / 2000 points, 4 rounds each (league rounds 1-16).
    private static List<MatchPairing.Slot> Rounds(params int[] limits)
    {
        var phases = limits.Select((l, i) => new LeaguePhase { Id = i + 1, PhaseNumber = i + 1, PointsLimit = l, Status = PhaseStatus.Upcoming }).ToList();
        var dated = phases.SelectMany(p => Enumerable.Range(1, 4).Select(r => new PhaseRound { PhaseId = p.Id, RoundNumber = r })).ToList();
        return MatchPairing.LeagueRounds(phases, dated, []);
    }

    [Fact]
    public void Swiss_starts_with_the_first_phase_at_the_leagues_limit()
    {
        var rounds = Rounds(500, 1000, 1500, 2000);
        Assert.Equal(13, MatchPairing.SwissStart(true, 2000, null, rounds));
        Assert.Equal(9, MatchPairing.SwissStart(true, 1500, null, rounds));
        Assert.Equal(1, MatchPairing.SwissStart(true, 500, null, rounds));
    }

    [Fact]
    public void A_limit_no_phase_reaches_means_round_robin_throughout()
    {
        Assert.Equal(17, MatchPairing.SwissStart(true, 3000, null, Rounds(500, 1000, 1500, 2000)));
    }

    [Fact]
    public void A_phase_above_the_limit_counts_as_reaching_it()
    {
        Assert.Equal(9, MatchPairing.SwissStart(true, 2000, null, Rounds(500, 1000, 2500)));
    }

    [Fact]
    public void A_managers_choice_wins_over_the_league_setting()
    {
        Assert.Equal(11, MatchPairing.SwissStart(true, 2000, 11, Rounds(500, 1000, 1500, 2000)));
    }

    [Fact]
    public void A_league_without_phases_is_Swiss_every_round()
    {
        Assert.Equal(1, MatchPairing.SwissStart(false, 2000, 5, Rounds(2000, 2000)));
    }

    [Fact]
    public void A_round_starts_the_day_after_the_one_before_ends()
    {
        // Ends 11:59 PM New York on Dec 22 (04:59 UTC Dec 23); a 14-day round began at midnight New York on Dec 9.
        var start = RoundTiming.StartOf(null, new DateTime(2026, 12, 23, 4, 59, 0, DateTimeKind.Utc), 14, DateTime.MinValue);
        Assert.Equal(new DateTime(2026, 12, 9, 5, 0, 0, DateTimeKind.Utc), start);
    }
}
