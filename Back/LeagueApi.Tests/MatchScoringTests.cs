using LeagueApi.Data.Entities;
using LeagueApi.Domain;

namespace LeagueApi.Tests;

public class MatchScoringTests
{
    [Theory]
    [InlineData(80, 60, Outcome.Win)]
    [InlineData(55, 70, Outcome.Loss)]
    [InlineData(66, 66, Outcome.Draw)]
    [InlineData(0, 0, Outcome.Draw)]
    public void Outcome_follows_the_victory_points(int mine, int theirs, Outcome expected) =>
        Assert.Equal(expected, MatchScoring.OutcomeFor(mine, theirs));

    [Theory]
    [InlineData(Outcome.Win, 3)]
    [InlineData(Outcome.Draw, 2)]
    [InlineData(Outcome.Loss, 1)]
    public void League_points_come_from_the_phase(Outcome outcome, int expected)
    {
        var phase = new LeaguePhase { Name = "Phase 1", WinPoints = 3, DrawPoints = 2, LossPoints = 1 };

        Assert.Equal(expected, MatchScoring.LeaguePoints(phase, outcome));
    }

    [Fact]
    public void The_last_phase_can_score_a_win_higher()
    {
        var phase4 = new LeaguePhase { Name = "Phase 4", PointsLimit = 2000, WinPoints = 5, DrawPoints = 2, LossPoints = 1 };

        Assert.Equal(5, MatchScoring.LeaguePoints(phase4, Outcome.Win));
    }
}
