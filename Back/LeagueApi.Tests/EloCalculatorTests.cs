using LeagueApi.Domain;

namespace LeagueApi.Tests;

public class EloCalculatorTests
{
    [Fact]
    public void Draw_between_equal_ratings_changes_nothing()
    {
        var c = EloCalculator.Calculate(1500, 1500, 60, 60, kFactor: 10);

        Assert.Equal(0.0, c.DeltaA);
        Assert.Equal(1500.0, c.NewRatingA);
        Assert.Equal(1500.0, c.NewRatingB);
    }

    [Fact]
    public void A_20_VP_win_between_equal_ratings_moves_half_of_K()
    {
        // margin multiplier is exactly 1 at 20 VP, no rating gap to damp, score − expected = 0.5.
        var c = EloCalculator.Calculate(1500, 1500, 80, 60, kFactor: 10);

        Assert.Equal(5.0, c.DeltaA);
        Assert.Equal(-5.0, c.DeltaB);
        Assert.Equal(1505.0, c.NewRatingA);
        Assert.Equal(1495.0, c.NewRatingB);
    }

    [Theory]
    [InlineData(1500, 1500, 70, 64, 10)]
    [InlineData(1620.37, 1488.12, 40, 85, 20)]
    [InlineData(1400, 1700, 66, 66, 5)]
    public void Changes_are_equal_and_opposite(double a, double b, int vpA, int vpB, double k)
    {
        var c = EloCalculator.Calculate(a, b, vpA, vpB, k);

        Assert.Equal(-c.DeltaA, c.DeltaB);
        Assert.Equal(Math.Round(a + c.DeltaA, 2), c.NewRatingA);
        Assert.Equal(Math.Round(b + c.DeltaB, 2), c.NewRatingB);
    }

    [Fact]
    public void A_bigger_victory_point_margin_moves_ratings_further()
    {
        var narrow = EloCalculator.Calculate(1500, 1500, 65, 60, 10).DeltaA;
        var reference = EloCalculator.Calculate(1500, 1500, 80, 60, 10).DeltaA;
        var crushing = EloCalculator.Calculate(1500, 1500, 100, 40, 10).DeltaA;

        Assert.True(narrow < reference);
        Assert.True(reference < crushing);
    }

    [Fact]
    public void An_upset_moves_ratings_further_than_the_favourite_winning()
    {
        var favouriteWins = EloCalculator.Calculate(1600, 1400, 80, 60, 10).DeltaA;
        var underdogWins = EloCalculator.Calculate(1400, 1600, 80, 60, 10).DeltaA;

        Assert.True(favouriteWins > 0);
        Assert.True(underdogWins > favouriteWins);
    }

    [Fact]
    public void A_higher_K_moves_ratings_further()
    {
        var phase1 = EloCalculator.Calculate(1500, 1500, 80, 60, 5).DeltaA;
        var phase4 = EloCalculator.Calculate(1500, 1500, 80, 60, 20).DeltaA;

        Assert.Equal(phase1 * 4, phase4);
    }

    [Fact]
    public void Ratings_are_rounded_to_two_decimals()
    {
        var c = EloCalculator.Calculate(1517.333, 1489.111, 71, 60, 10);

        Assert.Equal(Math.Round(c.DeltaA, 2), c.DeltaA);
        Assert.Equal(Math.Round(c.NewRatingA, 2), c.NewRatingA);
        Assert.Equal(Math.Round(c.NewRatingB, 2), c.NewRatingB);
    }
}
