using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.PlayerPage;
using LeagueApi.Services;

namespace LeagueApi.Tests;

/// <summary>
/// Rounds drawn ahead wait for their start: the Matches page keeps the finished round until the next one starts, and
/// Next up doesn't offer the next game early. And which round-robin rounds are drawn again when someone joins.
/// </summary>
public class RoundTimingTests
{
    private const int Ash = 1, Kat = 2;

    // A 7-day league: round 1 ends 11:59 PM New York Dec 23 (04:59 UTC Dec 24), round 2 runs Dec 24 to Dec 30.
    private static readonly DateTime Round1Ends = new(2026, 12, 24, 4, 59, 0, DateTimeKind.Utc);
    private static readonly DateTime Round2Starts = Round1Ends.AddMinutes(1);
    private static readonly DateTime Dec18 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    private static readonly League League = new() { Id = 4, Name = "Swiss Test", UsesPhases = false, RoundLengthDays = 7 };
    private static readonly LeaguePhase Season = new() { Id = 11, LeagueId = 4, PhaseNumber = 1, Name = "Season", PointsLimit = 2000, Status = PhaseStatus.Active };

    private static readonly List<PhaseRound> Rounds =
    [
        new() { PhaseId = 11, RoundNumber = 1, StartsOn = new DateOnly(2026, 12, 17), PlayBy = Round1Ends },
        new() { PhaseId = 11, RoundNumber = 2, StartsOn = new DateOnly(2026, 12, 24), PlayBy = Round1Ends.AddDays(7) },
    ];

    /// <summary>Round 1 played (and confirmed unless told otherwise); round 2 paired ahead on Dec 18, nothing entered.</summary>
    private static List<Match> Games(bool round1Confirmed = true) =>
    [
        new()
        {
            Id = 72, LeagueId = 4, PhaseId = 11, RoundNumber = 1, Player1Id = Kat, Player2Id = Ash,
            CreatedAt = new DateTime(2026, 12, 18, 5, 2, 0, DateTimeKind.Utc),
            Status = MatchStatus.Played, SubmittedAt = Dec18, SubmittedBy = Kat, Player1VP = 80, Player2VP = 60, WinnerId = Kat,
            ConfirmedAt = round1Confirmed ? Dec18 : null,
        },
        new() { Id = 73, LeagueId = 4, PhaseId = 11, RoundNumber = 2, Player1Id = Kat, Player2Id = Ash, CreatedAt = Dec18, Status = MatchStatus.Scheduled },
    ];

    private static LeagueMatchesBuilder.Data MatchesData(List<Match> games, List<LeaguePhase>? phases = null, List<PhaseRound>? rounds = null) => new()
    {
        League = League, Phases = phases ?? [Season],
        Members = [new() { LeagueId = 4, PlayerId = Ash }, new() { LeagueId = 4, PlayerId = Kat }],
        Names = new() { [Ash] = "Ash Rourke", [Kat] = "Kat Morrow" },
        Matches = games, Armies = [], Rosters = [], Rounds = rounds ?? Rounds,
    };

    [Fact]
    public void Between_rounds_the_finished_round_stays_current_and_the_next_stays_hidden()
    {
        var page = LeagueMatchesBuilder.Build(MatchesData(Games()), Ash, Dec18);

        Assert.Equal(1, page.Current!.RoundNumber);
        Assert.Equal("Confirmed", Assert.Single(page.Current.Matches).State);
        Assert.Empty(page.Rounds);   // round 2 isn't in the history either
    }

    [Fact]
    public void The_next_round_becomes_current_when_it_starts()
    {
        var page = LeagueMatchesBuilder.Build(MatchesData(Games()), Ash, Round2Starts);

        Assert.Equal(2, page.Current!.RoundNumber);
        Assert.Equal(1, Assert.Single(page.Rounds).RoundNumber);
    }

    [Fact]
    public void A_round_still_waiting_on_a_result_is_current()
    {
        var page = LeagueMatchesBuilder.Build(MatchesData(Games(round1Confirmed: false)), Ash, Dec18);

        Assert.Equal(1, page.Current!.RoundNumber);
        Assert.Equal("AwaitingConfirmation", Assert.Single(page.Current.Matches).State);
    }

    [Fact]
    public void Between_phases_the_last_round_of_the_finished_phase_stays_current()
    {
        // Phase 1 is finished; phase 2 is active but its first round, drawn ahead, starts Dec 24.
        var phase1 = new LeaguePhase { Id = 1, LeagueId = 4, PhaseNumber = 1, Name = "Phase 1", PointsLimit = 500, Status = PhaseStatus.Finished };
        var phase2 = new LeaguePhase { Id = 2, LeagueId = 4, PhaseNumber = 2, Name = "Phase 2", PointsLimit = 1000, Status = PhaseStatus.Active };
        var d = MatchesData(
            [
                new() { Id = 1, LeagueId = 4, PhaseId = 1, RoundNumber = 4, Player1Id = Kat, Player2Id = Ash, CreatedAt = Dec18.AddDays(-10),
                        Status = MatchStatus.Played, SubmittedAt = Dec18, ConfirmedAt = Dec18 },
                new() { Id = 2, LeagueId = 4, PhaseId = 2, RoundNumber = 1, Player1Id = Kat, Player2Id = Ash, CreatedAt = Dec18.AddDays(-10),
                        Status = MatchStatus.Scheduled },
            ],
            [phase1, phase2],
            [
                new() { PhaseId = 1, RoundNumber = 4, StartsOn = new DateOnly(2026, 12, 10), PlayBy = Dec18.AddHours(-8) },
                new() { PhaseId = 2, RoundNumber = 1, StartsOn = new DateOnly(2026, 12, 24), PlayBy = Round1Ends.AddDays(7) },
            ]);

        var page = LeagueMatchesBuilder.Build(d, Ash, Dec18);

        Assert.Equal((1, 4), (page.Current!.PhaseNumber, page.Current.RoundNumber));
        Assert.Empty(page.Rounds);
    }

    // ---------------------------------------------------------------- Next up

    private static PlayerPageData PlayerData(List<Match> games) => new()
    {
        League = League, Phases = [Season],
        Members = [new() { LeagueId = 4, PlayerId = Ash }, new() { LeagueId = 4, PlayerId = Kat }],
        PlayerNames = new() { [Ash] = "Ash Rourke", [Kat] = "Kat Morrow" },
        Standings = [], Rosters = [], Rounds = Rounds, Matches = games,
    };

    [Fact]
    public void Next_up_waits_for_the_round_to_start()
    {
        Assert.Null(PlayerPageBuilder.Matches(PlayerData(Games()), Ash, Ash, Dec18).NextUp);
        Assert.Equal(73, PlayerPageBuilder.Matches(PlayerData(Games()), Ash, Ash, Round2Starts).NextUp!.MatchId);
    }

    // ---------------------------------------------------------------- redraw on join

    // A growth league, 4 rounds per phase: league rounds 1-16, Swiss from 13 (phase 4).
    private static List<MatchPairing.Slot> Growth()
    {
        var phases = Enumerable.Range(1, 4).Select(i => new LeaguePhase { Id = i, PhaseNumber = i, PointsLimit = 500 * i }).ToList();
        var dated = phases.SelectMany(p => Enumerable.Range(1, 4).Select(r => new PhaseRound { PhaseId = p.Id, RoundNumber = r })).ToList();
        return MatchPairing.LeagueRounds(phases, dated, []);
    }

    [Fact]
    public void Joining_during_round_robin_redraws_the_round_robin_rounds_that_havent_started()
    {
        var redraw = MatchPairing.RoundsToRedraw(Growth(), r => r.LeagueRound <= 7, swissStart: 13);

        Assert.Equal([8, 9, 10, 11, 12], redraw.Select(r => r.LeagueRound));
    }

    [Fact]
    public void Joining_once_Swiss_is_next_redraws_nothing()
    {
        Assert.Empty(MatchPairing.RoundsToRedraw(Growth(), r => r.LeagueRound <= 12, swissStart: 13));
    }

    [Fact]
    public void Joining_a_league_without_phases_redraws_nothing()
    {
        Assert.Empty(MatchPairing.RoundsToRedraw(Growth(), r => r.LeagueRound <= 1, swissStart: 1));
    }

    [Fact]
    public void Joining_when_every_round_has_started_redraws_nothing()
    {
        Assert.Empty(MatchPairing.RoundsToRedraw(Growth(), _ => true, swissStart: 13));
    }
}
