using LeagueApi.Domain;

namespace LeagueApi.Tests;

public class SwissTests
{
    private static Swiss.Entrant P(int id, int wins, int byes = 0, double elo = 1500) => new(id, wins, elo, byes);

    private static (int, int) Pair((int A, int B) g) => (Math.Min(g.A, g.B), Math.Max(g.A, g.B));

    private static Func<int, int, int> Met(params (int, int)[] games)
    {
        var met = games.Select(Pair).CountBy(p => p).ToDictionary();
        return (a, b) => met.GetValueOrDefault(Pair((a, b)));
    }

    private static readonly Func<int, int, int> NoneYet = (_, _) => 0;

    [Fact]
    public void Players_on_the_same_wins_meet_top_down()
    {
        // Wins 3, 3, 2, 2, 1, 1: the pairs are fixed by wins whatever the shuffle.
        var players = new[] { P(1, 3), P(2, 3), P(3, 2), P(4, 2), P(5, 1), P(6, 1) };

        for (var seed = 0; seed < 20; seed++)
        {
            var pairing = Swiss.Pair(players, NoneYet, new Random(seed));
            Assert.Equal([(1, 2), (3, 4), (5, 6)], pairing.Games.Select(Pair).Order());
            Assert.Null(pairing.ByePlayerId);
        }
    }

    [Fact]
    public void Wins_decide_not_who_joined_first()
    {
        var pairing = Swiss.Pair([P(1, 0), P(2, 0), P(3, 4), P(4, 4)], NoneYet, new Random(1));

        Assert.Contains((3, 4), pairing.Games.Select(Pair));
    }

    [Fact]
    public void Players_on_the_same_wins_are_ranked_by_Elo()
    {
        // All on 2 wins: Elo puts them in the order 3, 1, 4, 2, so 3 v 1 and 4 v 2, whatever the seed.
        var players = new[] { P(1, 2, elo: 1550), P(2, 2, elo: 1480), P(3, 2, elo: 1600), P(4, 2, elo: 1500) };

        for (var seed = 0; seed < 20; seed++)
        {
            Assert.Equal([(1, 3), (2, 4)], Swiss.Pair(players, NoneYet, new Random(seed)).Games.Select(Pair).Order());
        }
    }

    [Fact]
    public void Wins_come_before_Elo()
    {
        // 2 has the higher Elo but fewer wins, so the two players on 3 wins meet.
        var pairing = Swiss.Pair([P(1, 3, elo: 1450), P(2, 1, elo: 1700), P(3, 3, elo: 1460), P(4, 1, elo: 1500)], NoneYet, new Random(0));

        Assert.Equal([(1, 3), (2, 4)], pairing.Games.Select(Pair).Order());
    }

    [Fact]
    public void The_bye_goes_to_the_lowest_Elo_among_the_fewest_wins() =>
        Assert.Equal(3, Swiss.Pair([P(1, 2), P(2, 0, elo: 1520), P(3, 0, elo: 1490)], NoneYet, new Random(0)).ByePlayerId);

    [Fact]
    public void A_rematch_is_avoided_by_pairing_down()
    {
        // 1 and 2 lead on 2 wins but have met; each plays the next player down instead.
        var pairing = Swiss.Pair([P(1, 2), P(2, 2), P(3, 1), P(4, 1)], Met((1, 2)), new Random(3));

        Assert.DoesNotContain((1, 2), pairing.Games.Select(Pair));
        Assert.Equal(0, pairing.Rematches);
    }

    [Fact]
    public void Backtracks_when_the_obvious_pairs_leave_a_rematch_at_the_bottom()
    {
        // Ranked 1-4 (fixed order: different wins). Greedy 1v2 would leave 3v4, who have met; 1v3 and 2v4 works.
        var pairing = Swiss.Pair([P(1, 3), P(2, 2), P(3, 1), P(4, 0)], Met((3, 4)), new Random(0));

        Assert.Equal([(1, 3), (2, 4)], pairing.Games.Select(Pair).Order());
        Assert.Equal(0, pairing.Rematches);
    }

    [Fact]
    public void When_every_pairing_has_a_rematch_the_fewest_are_allowed()
    {
        // Four players who have all met once: some rematch is unavoidable, and 1v2 (met twice) is avoided.
        var pairing = Swiss.Pair([P(1, 2), P(2, 2), P(3, 1), P(4, 1)],
            Met((1, 2), (1, 2), (1, 3), (1, 4), (2, 3), (2, 4), (3, 4)), new Random(5));

        Assert.DoesNotContain((1, 2), pairing.Games.Select(Pair));
        Assert.Equal(2, pairing.Rematches);
    }

    [Fact]
    public void With_an_odd_count_the_lowest_ranked_player_without_a_bye_sits_out()
    {
        // 5 is last but has had a bye, so 4 sits out.
        var pairing = Swiss.Pair([P(1, 3), P(2, 2), P(3, 2), P(4, 1), P(5, 0, byes: 1)], NoneYet, new Random(2));

        Assert.Equal(4, pairing.ByePlayerId);
        Assert.Equal(2, pairing.Games.Count);
        Assert.DoesNotContain(pairing.Games, g => g.Player1Id == 4 || g.Player2Id == 4);
    }

    [Fact]
    public void Once_everyone_has_had_a_bye_the_lowest_ranked_sits_out_again() =>
        Assert.Equal(3, Swiss.Pair([P(1, 2, 1), P(2, 1, 1), P(3, 0, 1)], NoneYet, new Random(0)).ByePlayerId);

    [Fact]
    public void The_same_seed_gives_the_same_draw_and_others_can_differ()
    {
        var players = Enumerable.Range(1, 8).Select(i => P(i, 0)).ToList();

        Assert.Equal(Swiss.Pair(players, NoneYet, new Random(42)).Games, Swiss.Pair(players, NoneYet, new Random(42)).Games);
        Assert.True(Enumerable.Range(0, 10).Select(s => string.Join(",", Swiss.Pair(players, NoneYet, new Random(s)).Games)).Distinct().Count() > 1);
    }

    [Fact]
    public void Everyone_plays_once_in_a_big_league()
    {
        var players = Enumerable.Range(1, 21).Select(i => P(i, i % 4)).ToList();
        var pairing = Swiss.Pair(players, NoneYet, new Random(7));

        var seen = pairing.Games.SelectMany(g => new[] { g.Player1Id, g.Player2Id }).Append(pairing.ByePlayerId!.Value);
        Assert.Equal(Enumerable.Range(1, 21), seen.Order());
    }

    [Fact]
    public void Needs_two_different_players()
    {
        Assert.Throws<ArgumentException>(() => Swiss.Pair([P(1, 0)], NoneYet, new Random()));
        Assert.Throws<ArgumentException>(() => Swiss.Pair([P(1, 0), P(1, 2)], NoneYet, new Random()));
    }
}
