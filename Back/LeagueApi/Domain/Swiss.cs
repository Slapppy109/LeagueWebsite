namespace LeagueApi.Domain;

/// <summary>
/// Swiss pairings by wins: players on the most wins meet each other, top down (1st v 2nd, 3rd v 4th ...). Players on
/// the same wins are ranked by Elo, highest first; only players level on both are shuffled (as at the start of a
/// league, when everyone has 0 wins and the starting Elo), so a new draw can pair those differently.
/// <list type="bullet">
/// <item>Rematches are avoided whenever some pairing avoids them; if none does, the fewest earlier meetings are allowed.</item>
/// <item>With an odd number of players one sits out: the lowest-ranked player among those with the fewest byes, so
/// nobody gets a second bye before everyone has had one.</item>
/// </list>
/// </summary>
public static class Swiss
{
    public sealed record Entrant(int PlayerId, int Wins, double Elo, int Byes);

    /// <param name="Rematches">How many of the games repeat an earlier meeting (0 when it could be avoided).</param>
    public sealed record Pairing(IReadOnlyList<(int Player1Id, int Player2Id)> Games, int? ByePlayerId, int Rematches);

    // shortcut: the search gives up on a strict pairing after this many steps and allows rematches; only matters for
    // leagues far bigger than 20 players, where a better pairing may exist but takes too long to find.
    private const int StepBudget = 200_000;

    /// <param name="earlierMeetings">How many times two players have already been paired in this league.</param>
    public static Pairing Pair(IReadOnlyList<Entrant> players, Func<int, int, int> earlierMeetings, Random random)
    {
        if (players.Count < 2) throw new ArgumentException("Swiss pairing needs at least two players.", nameof(players));
        if (players.Select(p => p.PlayerId).Distinct().Count() != players.Count) throw new ArgumentException("A player is listed twice.", nameof(players));

        // Rank: most wins, then highest Elo; players level on both are shuffled.
        var ranked = players.GroupBy(p => (p.Wins, p.Elo)).OrderByDescending(g => g.Key.Wins).ThenByDescending(g => g.Key.Elo)
            .SelectMany(g => g.OrderBy(_ => random.Next())).ToList();

        var fewestByes = players.Min(p => p.Byes);
        List<Entrant?> byeChoices = players.Count % 2 == 0
            ? [null]
            : ranked.Where(p => p.Byes == fewestByes).Reverse().Cast<Entrant?>().ToList();   // lowest-ranked first

        var ids = ranked.Select(p => p.PlayerId).ToList();
        var most = ids.SelectMany(a => ids.Where(b => b != a).Select(b => earlierMeetings(a, b))).DefaultIfEmpty(0).Max();
        for (var allowed = 0; allowed <= most; allowed++)
        {
            foreach (var bye in byeChoices)
            {
                var rest = ranked.Where(p => p != bye).Select(p => p.PlayerId).ToList();
                var steps = 0;
                var games = new List<(int, int)>();
                if (Search(rest, new bool[rest.Count], games, allowed, earlierMeetings, ref steps))
                {
                    return new Pairing(games, bye?.PlayerId, games.Count(g => earlierMeetings(g.Item1, g.Item2) > 0));
                }
            }
        }
        throw new InvalidOperationException("Unreachable: allowing the most earlier meetings always gives a pairing.");
    }

    /// <summary>Pairs the highest-ranked player still free with the next one down they may meet, backtracking when stuck.</summary>
    private static bool Search(List<int> ranked, bool[] used, List<(int, int)> games, int allowed, Func<int, int, int> met, ref int steps)
    {
        var first = Array.IndexOf(used, false);
        if (first < 0) return true;
        if (++steps > StepBudget) return false;

        used[first] = true;
        for (var j = first + 1; j < ranked.Count; j++)
        {
            if (used[j] || met(ranked[first], ranked[j]) > allowed) continue;
            used[j] = true;
            games.Add((ranked[first], ranked[j]));
            if (Search(ranked, used, games, allowed, met, ref steps)) return true;
            games.RemoveAt(games.Count - 1);
            used[j] = false;
        }
        used[first] = false;
        return false;
    }
}
