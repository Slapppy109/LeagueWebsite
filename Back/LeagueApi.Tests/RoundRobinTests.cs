using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using LeagueApi.Services;

namespace LeagueApi.Tests;

public class RoundRobinTests
{
    private static List<int> Players(int n) => Enumerable.Range(1, n).ToList();

    private static (int, int) Pair((int A, int B) g) => (Math.Min(g.A, g.B), Math.Max(g.A, g.B));

    private static void EachPlayerOncePerRound(IReadOnlyList<RoundRobin.Round> schedule, int players)
    {
        foreach (var round in schedule)
        {
            var seen = round.Games.SelectMany(g => new[] { g.Player1Id, g.Player2Id }).ToList();
            if (round.ByePlayerId is int bye) seen.Add(bye);
            Assert.Equal(Players(players), seen.Order());
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(9)]
    [InlineData(20)]
    public void A_full_cycle_has_everyone_meet_everyone_exactly_once(int n)
    {
        var schedule = RoundRobin.Schedule(Players(n), RoundRobin.CycleLength(n));

        EachPlayerOncePerRound(schedule, n);
        var pairs = schedule.SelectMany(r => r.Games).Select(Pair).ToList();
        Assert.Equal(n * (n - 1) / 2, pairs.Count);
        Assert.Equal(pairs.Count, pairs.Distinct().Count());
    }

    [Fact]
    public void With_an_odd_count_everyone_has_one_bye_per_cycle()
    {
        var schedule = RoundRobin.Schedule(Players(9), 9);

        Assert.All(schedule, r => Assert.Equal(4, r.Games.Count));
        Assert.Equal(Players(9), schedule.Select(r => r.ByePlayerId!.Value).Order());
    }

    [Fact]
    public void An_even_count_has_no_byes() =>
        Assert.All(RoundRobin.Schedule(Players(6), 5), r => Assert.Null(r.ByePlayerId));

    [Fact]
    public void Part_of_a_cycle_has_no_rematches()
    {
        var schedule = RoundRobin.Schedule(Players(9), 4);

        Assert.Equal(4, schedule.Count);
        var pairs = schedule.SelectMany(r => r.Games).Select(Pair).ToList();
        Assert.Equal(pairs.Count, pairs.Distinct().Count());
        Assert.Equal(4, schedule.Select(r => r.ByePlayerId).Distinct().Count());
    }

    [Fact]
    public void More_rounds_than_a_cycle_start_it_again()
    {
        var schedule = RoundRobin.Schedule(Players(4), 5);

        Assert.Equal(schedule[0].Games, schedule[3].Games);
        Assert.Equal(schedule[1].Games, schedule[4].Games);
    }

    [Fact]
    public void A_later_start_carries_on_the_cycle() =>
        Assert.Equal(
            RoundRobin.Schedule(Players(7), 7).Skip(3).Take(3).SelectMany(r => r.Games),
            RoundRobin.Schedule(Players(7), 3, start: 3).SelectMany(r => r.Games));

    [Fact]
    public void A_second_plan_picks_up_where_the_first_stopped()
    {
        var first = RoundRobin.Schedule(Players(9), 4);
        var met = first.SelectMany(r => r.Games).Select(Pair).ToHashSet();

        var start = RoundRobin.BestStart(Players(9), 5, (a, b) => met.Contains(Pair((a, b))) ? 1 : 0);
        var second = RoundRobin.Schedule(Players(9), 5, start);

        Assert.DoesNotContain(second.SelectMany(r => r.Games), g => met.Contains(Pair(g)));
        // Together the two plans are one full cycle: everyone has met everyone once.
        Assert.Equal(36, met.Union(second.SelectMany(r => r.Games).Select(Pair)).Count());
    }

    [Fact]
    public void The_same_order_gives_the_same_schedule() =>
        Assert.Equal(
            RoundRobin.Schedule([7, 3, 12, 5, 9], 5).SelectMany(r => r.Games),
            RoundRobin.Schedule([7, 3, 12, 5, 9], 5).SelectMany(r => r.Games));

    [Fact]
    public void Needs_two_different_players_and_a_round()
    {
        Assert.Throws<ArgumentException>(() => RoundRobin.Schedule([1], 1));
        Assert.Throws<ArgumentException>(() => RoundRobin.Schedule([1, 2, 1], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RoundRobin.Schedule([1, 2], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RoundRobin.Schedule([1, 2], 1, start: -1));
    }
}

/// <summary>Which rounds MatchPairing may still fill: rounds count through the league, across phases.</summary>
public class MatchPairingRoundsTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    // Phase 1 (finished) has games in rounds 1-2 but no PhaseRounds rows, like a league set up with SQL.
    // Phase 2 (active): rounds 1-4, the first two played, round 3 empty but past its deadline.
    // Phase 3 (upcoming): rounds 1-4.
    private static readonly List<LeaguePhase> Phases =
    [
        new() { Id = 10, PhaseNumber = 1, Status = PhaseStatus.Finished },
        new() { Id = 20, PhaseNumber = 2, Status = PhaseStatus.Active },
        new() { Id = 30, PhaseNumber = 3, Status = PhaseStatus.Upcoming },
    ];

    private static PhaseRound Round(int phaseId, int number, int day) =>
        new() { PhaseId = phaseId, RoundNumber = number, PlayBy = new DateTime(2026, 12, day, 4, 59, 0, DateTimeKind.Utc) };

    private static readonly List<PhaseRound> Dated =
    [
        Round(30, 2, 31), Round(30, 1, 30), Round(30, 3, 31), Round(30, 4, 31), // out of order on purpose
        Round(20, 1, 3), Round(20, 2, 10), Round(20, 3, 17), Round(20, 4, 24),
    ];

    private static List<MatchPairing.Slot> Open(params (int PhaseId, int RoundNumber)[] withGames)
    {
        var games = withGames.ToHashSet();
        return MatchPairing.OpenSlots(MatchPairing.LeagueRounds(Phases, Dated, games), games, Now);
    }

    [Fact]
    public void Rounds_are_numbered_through_the_league_in_phase_order()
    {
        var all = MatchPairing.LeagueRounds(Phases, Dated, [(10, 1), (10, 2)]);

        Assert.Equal(Enumerable.Range(1, 10), all.Select(s => s.LeagueRound));
        Assert.Equal([10, 10, 20, 20, 20, 20, 30, 30, 30, 30], all.Select(s => s.PhaseId));
        Assert.Equal([1, 2, 3, 4], all.Where(s => s.PhaseId == 30).Select(s => s.RoundNumber));
    }

    [Fact]
    public void Open_rounds_start_after_the_last_round_with_games_and_carry_on_into_the_next_phase()
    {
        var open = Open((10, 1), (10, 2), (20, 1), (20, 2));

        // Round 3 of phase 2 is past its deadline, so it is skipped.
        Assert.Equal([(20, 4), (30, 1), (30, 2), (30, 3), (30, 4)], open.Select(s => (s.PhaseId, s.RoundNumber)));
        Assert.Equal(6, open[0].LeagueRound);
    }

    [Fact]
    public void An_empty_round_before_one_with_games_is_not_filled()
    {
        var open = Open((10, 1), (10, 2), (30, 1));

        Assert.Equal([(30, 2), (30, 3), (30, 4)], open.Select(s => (s.PhaseId, s.RoundNumber)));
    }

    [Fact]
    public void Nothing_is_open_once_the_last_round_has_games() =>
        Assert.Empty(Open((30, 4)));
}
