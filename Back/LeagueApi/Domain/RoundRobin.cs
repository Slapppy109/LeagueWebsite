namespace LeagueApi.Domain;

/// <summary>
/// Round-robin pairings (the circle method): the first player stays put and everyone else moves one seat each round,
/// so over one cycle every player meets every other player exactly once. With an odd number of players one seat is
/// empty, and whoever sits opposite it has the bye: everyone gets exactly one bye per cycle.
/// A cycle is players − 1 rounds (even count) or players rounds (odd count). Fewer rounds give part of a cycle,
/// still with no rematches; more rounds start the cycle again, so players meet a second time.
/// </summary>
public static class RoundRobin
{
    public sealed record Round(IReadOnlyList<(int Player1Id, int Player2Id)> Games, int? ByePlayerId);

    /// <summary>Rounds needed for everyone to meet everyone once.</summary>
    public static int CycleLength(int players) => players < 2 ? 0 : players % 2 == 0 ? players - 1 : players;

    /// <param name="players">Player ids in seating order; the same order always gives the same schedule.</param>
    /// <param name="rounds">How many rounds to draw (at least 1).</param>
    /// <param name="start">Which round of the cycle to begin with (0 = its first), so a new plan can carry on a cycle.</param>
    public static IReadOnlyList<Round> Schedule(IReadOnlyList<int> players, int rounds, int start = 0)
    {
        if (players.Count < 2) throw new ArgumentException("A round robin needs at least two players.", nameof(players));
        if (players.Distinct().Count() != players.Count) throw new ArgumentException("A player is listed twice.", nameof(players));
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(start);

        var seats = players.Select(p => (int?)p).ToList();
        if (seats.Count % 2 == 1) seats.Add(null);   // the empty seat: its opponent has the bye
        var moving = seats.Count - 1;

        var schedule = new List<Round>(rounds);
        for (var r = 0; r < rounds; r++)
        {
            var shift = (start + r) % moving;
            var order = new List<int?>(seats.Count) { seats[0] };
            for (var i = 0; i < moving; i++) order.Add(seats[1 + (i + shift) % moving]);

            var games = new List<(int, int)>(seats.Count / 2);
            int? bye = null;
            for (var i = 0; i < seats.Count / 2; i++)
            {
                var (a, b) = (order[i], order[seats.Count - 1 - i]);
                if (a is null || b is null) bye = a ?? b;
                else games.Add((a.Value, b.Value));
            }
            schedule.Add(new Round(games, bye));
        }
        return schedule;
    }

    /// <summary>
    /// The start (see <see cref="Schedule"/>) whose games repeat the fewest earlier meetings, counting a pair that has
    /// met twice as two repeats; the earliest such start on a tie. A plan drawn after an earlier one then carries on
    /// its cycle instead of replaying the pairings just played.
    /// </summary>
    public static int BestStart(IReadOnlyList<int> players, int rounds, Func<int, int, int> earlierMeetings)
    {
        var cycle = players.Count % 2 == 0 ? players.Count - 1 : players.Count;
        return Enumerable.Range(0, cycle)
            .Select(start => (start, repeats: Schedule(players, rounds, start).SelectMany(r => r.Games).Sum(g => earlierMeetings(g.Player1Id, g.Player2Id))))
            .MinBy(x => x.repeats).start;
    }
}
