using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;

namespace LeagueApi.Tests;

public class RosterRulesTests
{
    private const int Me = 1, Them = 2;
    private static readonly DateTime Day = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    private static LeaguePhase Phase(PhaseStatus status = PhaseStatus.Active) =>
        new() { Id = 10, Name = "Phase 1", Status = status };

    private static PhaseRoster Roster(bool locked = false) =>
        new() { PhaseId = 10, PlayerId = Me, Faction = "Necrons", TotalPoints = 495, IsLocked = locked };

    /// <summary>A confirmed played game, days after <see cref="Day"/>. winner null = a draw.</summary>
    private static Match Confirmed(int id, int days, int? winner) => new()
    {
        Id = id, PhaseId = 10, Player1Id = Me, Player2Id = Them, Status = MatchStatus.Played,
        PlayedAt = Day.AddDays(days), SubmittedAt = Day.AddDays(days), ConfirmedAt = Day.AddDays(days).AddHours(1),
        WinnerId = winner, Player1VP = 70, Player2VP = 60
    };

    private static Match NoShow(int id, int days, int absent) => new()
    {
        Id = id, PhaseId = 10, Player1Id = Me, Player2Id = Them, Status = MatchStatus.Played,
        ResultType = MatchResultType.NoShow, NoShowPlayerId = absent, WinnerId = absent == Me ? Them : Me,
        PlayedAt = Day.AddDays(days), SubmittedAt = Day.AddDays(days), ConfirmedAt = Day.AddDays(days).AddHours(1)
    };

    private static RosterRules.RosterLock Evaluate(LeaguePhase phase, PhaseRoster? roster, params Match[] games) =>
        RosterRules.Evaluate(Me, phase, roster, games);

    [Fact]
    public void Locked_when_the_phase_is_not_active()
    {
        var result = Evaluate(Phase(PhaseStatus.Upcoming), Roster());

        Assert.False(result.CanEdit);
        Assert.Equal("The phase isn't active.", result.Reason);
    }

    [Fact]
    public void Locked_when_a_manager_locked_the_roster()
    {
        var result = Evaluate(Phase(), Roster(locked: true), Confirmed(1, 0, Them));

        Assert.False(result.CanEdit);
        Assert.Equal("A league manager has locked this roster.", result.Reason);
    }

    [Fact]
    public void Locked_while_a_result_waits_for_confirmation()
    {
        var waiting = Confirmed(1, 0, Them);
        waiting.ConfirmedAt = null;

        var result = Evaluate(Phase(), Roster(), waiting);

        Assert.False(result.CanEdit);
        Assert.Equal("A result is waiting for confirmation.", result.Reason);
    }

    [Fact]
    public void A_disputed_result_does_not_lock_the_roster()
    {
        var disputed = Confirmed(1, 0, Them);
        disputed.ConfirmedAt = null;
        disputed.Status = MatchStatus.Disputed;

        var result = Evaluate(Phase(), null, disputed);

        Assert.True(result.CanEdit);
        Assert.Equal("No roster submitted yet.", result.Reason);
    }

    [Fact]
    public void Open_before_the_first_roster()
    {
        var result = Evaluate(Phase(), null);

        Assert.True(result.CanEdit);
        Assert.Equal("No roster submitted yet.", result.Reason);
    }

    [Fact]
    public void Open_before_the_first_game()
    {
        var result = Evaluate(Phase(), Roster());

        Assert.True(result.CanEdit);
        Assert.Equal("No games played this phase yet.", result.Reason);
    }

    [Fact]
    public void Locked_after_a_win()
    {
        var result = Evaluate(Phase(), Roster(), Confirmed(1, 0, Me));

        Assert.False(result.CanEdit);
        Assert.Equal("Your last game was a win.", result.Reason);
    }

    [Fact]
    public void Open_after_a_loss()
    {
        var result = Evaluate(Phase(), Roster(), Confirmed(1, 0, Them));

        Assert.True(result.CanEdit);
        Assert.Equal("Your last game was a loss.", result.Reason);
    }

    [Fact]
    public void Open_after_a_draw()
    {
        var result = Evaluate(Phase(), Roster(), Confirmed(1, 0, winner: null));

        Assert.True(result.CanEdit);
        Assert.Equal("Your last game was a draw.", result.Reason);
    }

    [Fact]
    public void Open_after_missing_a_game()
    {
        var result = Evaluate(Phase(), Roster(), NoShow(1, 0, absent: Me));

        Assert.True(result.CanEdit);
        Assert.Equal("You missed your last game.", result.Reason);
    }

    [Fact]
    public void Locked_after_a_win_by_default()
    {
        var result = Evaluate(Phase(), Roster(), NoShow(1, 0, absent: Them));

        Assert.False(result.CanEdit);
        Assert.Equal("Your last game was a win by default.", result.Reason);
    }

    [Fact]
    public void Only_the_latest_game_counts()
    {
        // An older win, then a loss: the loss is the last game, so the roster is open.
        var result = Evaluate(Phase(), Roster(), Confirmed(1, 0, Me), Confirmed(2, 3, Them));

        Assert.True(result.CanEdit);
        Assert.Equal("Your last game was a loss.", result.Reason);
    }

    [Fact]
    public void Other_players_games_are_ignored()
    {
        var notMine = Confirmed(1, 5, winner: 3);
        notMine.Player1Id = 3;
        notMine.Player2Id = 4;

        var result = Evaluate(Phase(), Roster(), Confirmed(2, 0, Them), notMine);

        Assert.True(result.CanEdit);
        Assert.Equal("Your last game was a loss.", result.Reason);
    }
}
