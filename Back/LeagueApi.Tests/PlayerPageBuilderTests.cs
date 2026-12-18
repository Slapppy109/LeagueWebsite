using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.PlayerPage;

namespace LeagueApi.Tests;

/// <summary>The Player page rules that don't need a database: rounds, painting and the roster lock wording.</summary>
public class PlayerPageBuilderTests
{
    private const int Me = 1, Other = 2;

    private static DateTime Utc(int month, int day) => new(2026, month, day, 4, 59, 0, DateTimeKind.Utc);

    private static LeaguePhase Phase(int id, int number, PhaseStatus status, int maxPaint = 3) => new()
    {
        Id = id, LeagueId = 7, PhaseNumber = number, Name = $"Phase {number}", PointsLimit = 500 * number,
        MaxPaintPoints = maxPaint, Status = status
    };

    private static PhaseRound Round(int phaseId, int number, DateTime? playBy) => new()
    {
        PhaseId = phaseId, RoundNumber = number, PlayBy = playBy,
        StartsOn = playBy is null ? null : DateOnly.FromDateTime(playBy.Value.AddDays(-7))
    };

    private static PlayerPageData Data(bool usesPhases, List<LeaguePhase> phases, List<PhaseRound>? rounds = null,
        List<PaintSubmission>? paint = null, Dictionary<int, DateTime>? phaseEnds = null) => new()
    {
        League = new League { Id = 7, Name = "Test League", UsesPhases = usesPhases, StartingElo = 1500 },
        Phases = phases,
        Members =
        [
            new LeagueMember { LeagueId = 7, PlayerId = Me, CurrentElo = 1500 },
            new LeagueMember { LeagueId = 7, PlayerId = Other, CurrentElo = 1500 },
        ],
        PlayerNames = new Dictionary<int, string> { [Me] = "Ash Rourke", [Other] = "Marcus Webb" },
        Standings = [],
        Rosters = [],
        Rounds = rounds ?? new(),
        PaintSubmissions = paint ?? new(),
        PhaseEnds = phaseEnds ?? new(),
    };

    // ---------------------------------------------------------------- current round

    private static readonly List<PhaseRound> ThreeRounds =
        [Round(11, 1, Utc(12, 19)), Round(11, 2, Utc(12, 26)), Round(11, 3, new DateTime(2027, 1, 2, 4, 59, 0, DateTimeKind.Utc))];

    // ---------------------------------------------------------------- next round's start (My leagues, not paired)

    [Fact]
    public void Next_round_is_the_first_that_has_not_started()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], ThreeRounds);

        Assert.Equal(new DateOnly(2026, 12, 26), PlayerPageBuilder.NextRoundStartsOn(d, Utc(12, 20)));
    }

    [Fact]
    public void Next_round_can_be_in_the_next_phase()
    {
        var d = Data(true, [Phase(11, 1, PhaseStatus.Active), Phase(12, 2, PhaseStatus.Upcoming)],
            [Round(12, 1, new DateTime(2027, 1, 9, 4, 59, 0, DateTimeKind.Utc)), .. ThreeRounds]);

        Assert.Equal(new DateOnly(2027, 1, 2), PlayerPageBuilder.NextRoundStartsOn(d, new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void No_next_round_once_every_round_has_started()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], ThreeRounds);

        Assert.Null(PlayerPageBuilder.NextRoundStartsOn(d, new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void No_round_without_an_active_phase()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Upcoming)], ThreeRounds);

        Assert.Null(PlayerPageBuilder.CurrentRound(d, Utc(12, 20)));
    }

    [Fact]
    public void No_round_when_the_active_phase_has_none()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)]);

        Assert.Null(PlayerPageBuilder.CurrentRound(d, Utc(12, 20)));
    }

    [Fact]
    public void The_round_being_played_is_the_first_whose_deadline_has_not_passed()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], ThreeRounds);

        var round = PlayerPageBuilder.CurrentRound(d, Utc(12, 20));

        Assert.NotNull(round);
        Assert.Equal(2, round.RoundNumber);
        Assert.Equal(3, round.RoundCount);
        Assert.Equal(Utc(12, 26), round.PlayBy);
        Assert.Equal(new DateOnly(2026, 12, 19), round.StartsOn);
    }

    [Fact]
    public void A_round_is_still_current_at_its_deadline()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], ThreeRounds);

        Assert.Equal(1, PlayerPageBuilder.CurrentRound(d, Utc(12, 19))!.RoundNumber);
    }

    [Fact]
    public void After_the_last_deadline_the_last_round_is_shown()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], ThreeRounds);

        Assert.Equal(3, PlayerPageBuilder.CurrentRound(d, new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Utc))!.RoundNumber);
    }

    [Fact]
    public void A_round_without_a_deadline_counts_as_open()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], [Round(11, 1, Utc(12, 19)), Round(11, 2, null)]);

        Assert.Equal(2, PlayerPageBuilder.CurrentRound(d, Utc(12, 20))!.RoundNumber);
    }

    [Fact]
    public void Rounds_of_other_phases_are_not_counted()
    {
        var phases = new List<LeaguePhase> { Phase(11, 1, PhaseStatus.Finished), Phase(12, 2, PhaseStatus.Active) };
        var rounds = new List<PhaseRound> { Round(11, 1, Utc(11, 7)), Round(11, 2, Utc(11, 14)), Round(12, 1, Utc(12, 19)) };

        var round = PlayerPageBuilder.CurrentRound(Data(true, phases, rounds), Utc(12, 1))!;

        Assert.Equal(1, round.RoundNumber);
        Assert.Equal(1, round.RoundCount);
    }

    [Fact]
    public void League_detail_carries_the_round_and_whether_the_league_uses_phases()
    {
        var future = new DateTime(2099, 1, 1, 4, 59, 0, DateTimeKind.Utc);
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], [Round(11, 1, future), Round(11, 2, future.AddDays(7))]);

        var league = PlayerPageBuilder.League(d);

        Assert.False(league.UsesPhases);
        Assert.Equal(11, league.CurrentPhaseId);
        Assert.Equal(1, league.CurrentRound!.RoundNumber);
        Assert.Equal(2, league.CurrentRound.RoundCount);
    }

    // ---------------------------------------------------------------- painting

    [Fact]
    public void A_league_without_phases_has_no_painting()
    {
        var paint = new List<PaintSubmission> { new() { PhaseId = 11, PlayerId = Me, BeforePhotoId = Guid.NewGuid() } };
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active)], paint: paint);

        Assert.Empty(PlayerPageBuilder.Painting(d, Me, Me));
    }

    [Fact]
    public void Painting_lists_started_phases_newest_first()
    {
        var d = Data(true, [Phase(11, 1, PhaseStatus.Finished), Phase(12, 2, PhaseStatus.Active), Phase(13, 3, PhaseStatus.Upcoming)]);

        var painting = PlayerPageBuilder.Painting(d, Me, Me);

        Assert.Equal(new[] { 2, 1 }, painting.Select(p => p.PhaseNumber));
        Assert.Equal("Before photo needed", painting[0].PaintStatus);
        Assert.Equal("No photos", painting[1].PaintStatus);
    }

    [Fact]
    public void Only_the_owner_can_upload_and_only_in_the_active_phase()
    {
        var d = Data(true, [Phase(11, 1, PhaseStatus.Finished), Phase(12, 2, PhaseStatus.Active)]);

        Assert.True(PlayerPageBuilder.Painting(d, Me, Me).Single(p => p.PhaseId == 12).CanUpload);
        Assert.False(PlayerPageBuilder.Painting(d, Me, Me).Single(p => p.PhaseId == 11).CanUpload);
        Assert.False(PlayerPageBuilder.Painting(d, Me, Other).Single(p => p.PhaseId == 12).CanUpload);
        Assert.False(PlayerPageBuilder.Painting(d, Me, viewerId: null).Single(p => p.PhaseId == 12).CanUpload);
    }

    [Fact]
    public void Uploads_close_at_the_phases_last_deadline()
    {
        var past = DateTime.UtcNow.AddMinutes(-1);
        var d = Data(true, [Phase(12, 1, PhaseStatus.Active)], phaseEnds: new Dictionary<int, DateTime> { [12] = past });

        var phase = PlayerPageBuilder.Painting(d, Me, Me).Single();

        Assert.False(phase.CanUpload);
        Assert.Equal(past, phase.UploadsCloseAt);
    }

    [Fact]
    public void Paint_status_follows_the_photos()
    {
        var before = new PaintSubmission { PhaseId = 12, PlayerId = Me, BeforePhotoId = Guid.NewGuid() };
        var d = Data(true, [Phase(12, 1, PhaseStatus.Active)], paint: [before]);
        Assert.Equal("In progress", PlayerPageBuilder.Painting(d, Me, Me).Single().PaintStatus);

        before.AfterPhotoId = Guid.NewGuid();
        Assert.Equal("Awaiting review", PlayerPageBuilder.Painting(d, Me, Me).Single().PaintStatus);
    }

    // ---------------------------------------------------------------- summary: at a glance

    [Fact]
    public void Without_phases_at_a_glance_has_no_paint_status_or_paint_points()
    {
        var d = Data(false, [Phase(11, 1, PhaseStatus.Active, maxPaint: 3)]);

        var glance = PlayerPageBuilder.Summary(d, Me, Me, avatarUrl: null).AtAGlance;

        Assert.Equal("", glance.PaintStatus);
        Assert.Equal(0, glance.PaintPointsMax);
        Assert.Equal(0, glance.PaintPointsEarned);
    }

    [Fact]
    public void With_phases_at_a_glance_counts_paint_points_of_started_phases()
    {
        var d = Data(true, [Phase(11, 1, PhaseStatus.Finished), Phase(12, 2, PhaseStatus.Active), Phase(13, 3, PhaseStatus.Upcoming)]);

        var glance = PlayerPageBuilder.Summary(d, Me, Me, avatarUrl: null).AtAGlance;

        Assert.Equal("Before photo needed", glance.PaintStatus);
        Assert.Equal(6, glance.PaintPointsMax);
    }

    [Theory]
    [InlineData(true, "No phase is active.")]
    [InlineData(false, "The league isn't running.")]
    public void Roster_reason_before_the_league_starts(bool usesPhases, string expected)
    {
        var d = Data(usesPhases, [Phase(11, 1, PhaseStatus.Upcoming)]);

        var roster = PlayerPageBuilder.Summary(d, Me, Me, avatarUrl: null).AtAGlance.Roster;

        Assert.False(roster.CanEdit);
        Assert.Equal(expected, roster.Reason);
    }

    [Fact]
    public void Other_players_see_open_or_locked_not_the_owners_reason()
    {
        var d = Data(true, [Phase(11, 1, PhaseStatus.Active)]);

        Assert.Equal("No roster submitted yet.", PlayerPageBuilder.Summary(d, Me, Me, null).AtAGlance.Roster.Reason);
        Assert.Equal("Open for changes", PlayerPageBuilder.Summary(d, Me, Other, null).AtAGlance.Roster.Reason);
    }
}
