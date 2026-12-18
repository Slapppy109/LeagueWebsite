using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// Pairs players automatically, following the league's plan, and saves the games into Matches (status Scheduled).
/// Rounds are counted through the league in phase order (round 8 of 16).
/// <list type="bullet">
/// <item>The plan: round robin until the first phase whose points limit is at least the league's SwissFromPoints (2000
/// by default), then Swiss to the end. A manager can move where Swiss starts (SwissStartRound) for rounds that haven't
/// started. A league without phases is Swiss every round.</item>
/// <item>Round robin: every round-robin round is drawn as soon as the league is active, so the Manage page can show
/// them ahead. It starts at the point of the cycle that repeats the fewest games already played.</item>
/// <item>Swiss: one round at a time, only once every game of the round before has a confirmed result (or was closed).
/// It counts Swiss rounds only: round-robin wins, meetings and byes are left out; Elo is the usual Elo. Ranked by Swiss
/// wins (wins by default included), ties by Elo, exact ties at random; rematches avoided while possible; the bye goes
/// to the lowest-ranked player with the fewest Swiss byes.</item>
/// <item>Closing: from the round before the first Swiss round on, games still open at the round's deadline close by
/// themselves: an entered result is confirmed as entered; a game nobody entered is cancelled as not played (no
/// points, no Elo). Disputed games stay open until a manager settles them, and hold up the next Swiss round.</item>
/// <item>Players: the league's members whose account isn't deleted. Someone who joins during round robin has the rounds
/// that haven't started drawn again with them in (RedrawForNewMemberAsync); a later joiner sits out rounds already
/// under way. Deleting an account cancels its unplayed games, so their opponents get a bye.</item>
/// <item>Rounds: the PhaseRounds rows of phases that haven't finished, after the last round that already has a game,
/// skipping empty rounds whose deadline has passed. Games drawn ahead stay hidden on the Matches page, and reach the
/// bell (RoundStartNotices), when their round comes up.</item>
/// </list>
/// SyncAsync runs every minute (BeforePhotoRequestService). Callers of SetPlanAsync check the signed-in manager.
/// </summary>
public class MatchPairing(LeagueDbContext db, MatchWorkflow workflow, ILogger<MatchPairing> logger)
{
    /// <summary>One round of a league: where it sits and when it must be played by.</summary>
    public sealed record Slot(int PhaseId, int PhaseNumber, int RoundNumber, PhaseStatus PhaseStatus, DateOnly? StartsOn, DateTime? PlayBy)
    {
        /// <summary>Position in the whole league, counting every round of every phase in order (1, 2, 3 ...).</summary>
        public int LeagueRound { get; init; }
        public int PointsLimit { get; init; }
    }

    public sealed record PlannedRound(Slot Slot, IReadOnlyList<(int Player1Id, int Player2Id)> Games, int? ByePlayerId);

    public sealed record GameRow(int Id, int PhaseId, int RoundNumber, int Player1Id, int Player2Id, MatchStatus Status,
        DateTime CreatedAt, DateTime? SubmittedAt, DateTime? ConfirmedAt, int? WinnerId);

    /// <summary>Everything the Manage page's Pairings tab shows.</summary>
    /// <param name="NextRound">The first round that hasn't started; null once every round has.</param>
    /// <param name="FutureRoundRobin">Round-robin rounds already drawn that haven't started.</param>
    /// <param name="NextSwiss">The next Swiss round to pair (no games yet); null when none is left.</param>
    /// <param name="WaitingOn">The round NextSwiss waits for, once it has started; its games still open are in OpenGames.</param>
    public sealed record View(League League, IReadOnlyList<Slot> Rounds, int SwissStart, int DefaultSwissStart, Slot? NextRound,
        bool CanChangePlan, IReadOnlyList<PlannedRound> FutureRoundRobin, Slot? NextSwiss, Slot? WaitingOn, int WaitingOnGames,
        IReadOnlyList<GameRow> OpenGames);

    private sealed record State(League League, List<LeagueMember> Members, List<GameRow> Games, List<GameRow> Cancelled,
        List<Slot> Rounds, List<Slot> Open, int SwissStart, int DefaultSwissStart, DateTime Now)
    {
        public IEnumerable<GameRow> GamesIn(Slot s) => Games.Where(g => g.PhaseId == s.PhaseId && g.RoundNumber == s.RoundNumber);
        public bool Started(Slot s) => Now >= RoundStartNotices.StartOf(s.StartsOn, s.PlayBy, League.RoundLengthDays,
            GamesIn(s).Select(g => (DateTime?)g.CreatedAt).Min() ?? DateTime.MinValue);
    }

    // ---------------- The plan ----------------

    /// <summary>
    /// The first league round paired the Swiss way: 1 without phases; else the manager's choice; else the first round
    /// of the first phase at or above <paramref name="swissFromPoints"/>; past the last round (all round robin) if none is.
    /// </summary>
    public static int SwissStart(bool usesPhases, int swissFromPoints, int? managerChoice, IReadOnlyList<Slot> rounds)
    {
        if (!usesPhases) return 1;
        if (managerChoice is int chosen) return chosen;
        return rounds.FirstOrDefault(r => r.PointsLimit >= swissFromPoints)?.LeagueRound ?? rounds.Count + 1;
    }

    /// <summary>The Pairings tab's view of a league; null when the league doesn't exist.</summary>
    public async Task<View?> ViewAsync(int leagueId, CancellationToken ct)
    {
        var s = await LoadAsync(leagueId, ct);
        if (s is null) return null;
        var next = s.Rounds.FirstOrDefault(r => !s.Started(r));
        var future = s.Rounds
            .Where(r => r.LeagueRound < s.SwissStart && !s.Started(r) && s.GamesIn(r).Any())
            .Select(r => Planned(s, r))
            .ToList();
        var nextSwiss = s.Open.FirstOrDefault(r => r.LeagueRound >= s.SwissStart);
        var waitingOn = nextSwiss is null ? null : Previous(s, nextSwiss);
        if (waitingOn is not null && !s.Started(waitingOn)) waitingOn = null;
        var open = waitingOn is null ? [] : s.GamesIn(waitingOn).Where(g => g.ConfirmedAt is null).ToList();
        var canChange = s.League.UsesPhases && next is not null && s.SwissStart >= next.LeagueRound && s.League.Status != LeagueStatus.Finished;
        return new View(s.League, s.Rounds, s.SwissStart, s.DefaultSwissStart, next, canChange, future, nextSwiss, waitingOn,
            waitingOn is null ? 0 : s.GamesIn(waitingOn).Count(), open);
    }

    /// <summary>
    /// A manager moves where Swiss starts (null: back to the league setting). Only rounds that haven't started can
    /// change, and not once Swiss is under way. Games drawn for rounds that haven't started are taken back, then the
    /// plan is drawn again straight away.
    /// </summary>
    public async Task<StepResult> SetPlanAsync(int leagueId, int? swissStartRound, CancellationToken ct)
    {
        var s = await LoadAsync(leagueId, ct);
        if (s is null) return StepResult.NotFound("League not found.");
        if (!s.League.UsesPhases) return StepResult.Invalid("A league without phases is Swiss every round.");
        if (s.League.Status == LeagueStatus.Finished) return StepResult.Conflict("This league has finished.");
        var next = s.Rounds.FirstOrDefault(r => !s.Started(r));
        if (next is null) return StepResult.Conflict("Every round has started, so the plan can't change.");
        if (s.SwissStart < next.LeagueRound) return StepResult.Conflict("Swiss has already started, so the plan can't change.");
        if (swissStartRound is int r && (r < next.LeagueRound || r > s.Rounds.Count))
            return StepResult.Invalid($"Choose a round from {next.LeagueRound} to {s.Rounds.Count}.");

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var league = await db.Leagues.SingleAsync(l => l.Id == leagueId, ct);
            league.SwissStartRound = swissStartRound == s.DefaultSwissStart ? null : swissStartRound;
            // Take back every game drawn for a round that hasn't started; nothing has been played or announced in them.
            var unstarted = s.Rounds.Where(x => x.LeagueRound >= next.LeagueRound).Select(x => (x.PhaseId, x.RoundNumber)).ToHashSet();
            var ids = s.Games.Where(g => unstarted.Contains((g.PhaseId, g.RoundNumber)) && g.SubmittedAt is null && g.Status == MatchStatus.Scheduled)
                .Select(g => g.Id).ToList();
            await db.Matches.Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync(ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (s.League.Status == LeagueStatus.Active) await SyncLeagueAsync(leagueId, ct);
        return StepResult.Success;
    }

    /// <summary>
    /// Someone joined the league. While round robin still has rounds to come, those that haven't started are taken
    /// back and drawn again with the newcomer in, so they get games instead of a bye every round. Swiss rounds are left
    /// alone (a newcomer is in the next Swiss pairing anyway), and so is a plan where a round that hasn't started
    /// already has a result. Call after the join is saved; a failure is logged, never thrown, since the join stands.
    /// Returns the games drawn.
    /// </summary>
    public async Task<int> RedrawForNewMemberAsync(int leagueId, CancellationToken ct)
    {
        try
        {
            var s = await LoadAsync(leagueId, ct);
            if (s is null || s.League.Status != LeagueStatus.Active) return 0;
            var redraw = RoundsToRedraw(s.Rounds, s.Started, s.SwissStart).Select(r => (r.PhaseId, r.RoundNumber)).ToHashSet();
            var games = s.Games.Where(g => redraw.Contains((g.PhaseId, g.RoundNumber))).ToList();
            if (games.Count == 0 || games.Any(g => g.SubmittedAt is not null || g.Status != MatchStatus.Scheduled)) return 0;

            var ids = games.Select(g => g.Id).ToList();
            await db.Matches.Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync(ct);
            var drawn = await SyncLeagueAsync(leagueId, ct);
            logger.LogInformation("League {LeagueId}: a player joined, so {Rounds} round-robin round(s) were drawn again ({Games} games).",
                leagueId, redraw.Count, drawn);
            return drawn;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Redrawing league {LeagueId} after a player joined failed; the next minute's run draws any empty rounds.", leagueId);
            return 0;
        }
    }

    /// <summary>
    /// The round-robin rounds a newcomer can still be drawn into: from the first round that hasn't started up to the
    /// round before Swiss begins. Empty once every round has started or Swiss is under way.
    /// </summary>
    public static List<Slot> RoundsToRedraw(IReadOnlyList<Slot> rounds, Func<Slot, bool> started, int swissStart)
    {
        var next = rounds.FirstOrDefault(r => !started(r));
        return next is null ? [] : rounds.Where(r => r.LeagueRound >= next.LeagueRound && r.LeagueRound < swissStart).ToList();
    }

    // ---------------- Every minute ----------------

    /// <summary>Closes rounds that have ended and pairs what's due, in every active league. Returns games drawn or closed.</summary>
    public async Task<int> SyncAsync(CancellationToken ct)
    {
        var ids = await db.Leagues.AsNoTracking().Where(l => l.Status == LeagueStatus.Active).Select(l => l.Id).ToListAsync(ct);
        var changed = 0;
        foreach (var id in ids)
        {
            try { changed += await SyncLeagueAsync(id, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Pairing league {LeagueId} failed.", id); }
        }
        return changed;
    }

    public async Task<int> SyncLeagueAsync(int leagueId, CancellationToken ct)
    {
        var s = await LoadAsync(leagueId, ct);
        if (s is null || s.League.Status != LeagueStatus.Active) return 0;
        var changed = await CloseEndedRoundsAsync(s, ct);
        if (changed > 0) s = (await LoadAsync(leagueId, ct))!;
        if (s.Members.Count < 2) return changed;

        // Round robin: every remaining round before Swiss starts, all at once.
        var roundRobin = s.Open.Where(r => r.LeagueRound < s.SwissStart).ToList();
        if (roundRobin.Count > 0)
        {
            var players = s.Members.Select(m => m.PlayerId).ToList();
            var start = RoundRobin.BestStart(players, roundRobin.Count, Meetings(s.Games));
            var schedule = RoundRobin.Schedule(players, roundRobin.Count, start);
            await SaveAsync(leagueId, schedule.Select((r, i) => new PlannedRound(roundRobin[i], r.Games, r.ByePlayerId)), ct);
            return changed + schedule.Sum(r => r.Games.Count);
        }

        // Swiss: the next round, once every game of the round before has a confirmed result or was closed.
        var next = s.Open.FirstOrDefault();
        if (next is null || next.LeagueRound < s.SwissStart) return changed;
        var previous = Previous(s, next);
        if (previous is not null && s.GamesIn(previous).Any(g => g.ConfirmedAt is null)) return changed;

        var swissRounds = s.Rounds.Where(r => r.LeagueRound >= s.SwissStart).Select(r => (r.PhaseId, r.RoundNumber)).ToHashSet();
        var swissGames = s.Games.Where(g => swissRounds.Contains((g.PhaseId, g.RoundNumber))).ToList();
        var wins = swissGames.Where(g => g.ConfirmedAt is not null && g.WinnerId is not null).CountBy(g => g.WinnerId!.Value).ToDictionary();
        var byes = Byes(s, s.Rounds.Where(r => r.LeagueRound >= s.SwissStart && r.LeagueRound < next.LeagueRound));
        var entrants = s.Members
            .Select(m => new Swiss.Entrant(m.PlayerId, wins.GetValueOrDefault(m.PlayerId), m.CurrentElo, byes.GetValueOrDefault(m.PlayerId)))
            .ToList();
        var pairing = Swiss.Pair(entrants, Meetings(swissGames), new Random());
        await SaveAsync(leagueId, [new PlannedRound(next, pairing.Games, pairing.ByePlayerId)], ct);
        logger.LogInformation("League {LeagueId}: Swiss round {Round} paired ({Games} games).", leagueId, next.LeagueRound, pairing.Games.Count);
        return changed + pairing.Games.Count;
    }

    /// <summary>
    /// From the round before the first Swiss round on, closes the games still open after their round's deadline: an
    /// entered result is confirmed as entered; a game nobody entered is cancelled as not played. Disputes stay open.
    /// </summary>
    private async Task<int> CloseEndedRoundsAsync(State s, CancellationToken ct)
    {
        if (s.SwissStart > s.Rounds.Count) return 0;   // round robin throughout: rounds stay open as before
        var due = s.Rounds.Where(r => r.LeagueRound >= s.SwissStart - 1 && r.PlayBy is DateTime end && s.Now > end).ToList();
        var games = due.SelectMany(s.GamesIn).Where(g => g.ConfirmedAt is null && g.Status != MatchStatus.Disputed).ToList();
        var closed = 0;
        foreach (var g in games.Where(g => g.SubmittedAt is not null))
        {
            var result = await workflow.ConfirmAsync(g.Id, null, ct, "Your result was confirmed automatically at the end of the round.");
            if (result.Ok) closed++;
            else logger.LogWarning("Closing match {MatchId} at the end of its round skipped: {Error}", g.Id, result.Error);
        }

        var notPlayed = games.Where(g => g.SubmittedAt is null).Select(g => g.Id).ToList();
        if (notPlayed.Count == 0) return closed;
        var matches = await db.Matches.Where(m => notPlayed.Contains(m.Id)).ToListAsync(ct);
        var playerIds = matches.SelectMany(m => new[] { m.Player1Id, m.Player2Id }).Distinct().ToList();
        var names = await db.Players.AsNoTracking().Where(p => playerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct);
        foreach (var m in matches)
        {
            m.Status = MatchStatus.Cancelled;
            m.Notes = NotPlayedNote;
            foreach (var (player, opponent) in new[] { (m.Player1Id, m.Player2Id), (m.Player2Id, m.Player1Id) })
            {
                db.Notifications.Add(new Notification
                {
                    RecipientPlayerId = player, LeagueId = m.LeagueId, PhaseId = m.PhaseId, MatchId = m.Id, Type = NotPlayedType,
                    Message = $"Your game against {names.GetValueOrDefault(opponent, "your opponent")} wasn't entered by the end of the round, so it was closed as not played: no league points and no Elo.",
                    CreatedAt = s.Now
                });
            }
        }
        await db.SaveChangesAsync(ct);
        return closed + matches.Count;
    }

    public const string NotPlayedType = "MatchNotPlayed";
    public const string NotPlayedNote = "Not played by the end of the round.";

    // ---------------- Helpers ----------------

    private async Task<State?> LoadAsync(int leagueId, CancellationToken ct)
    {
        var league = await db.Leagues.AsNoTracking().SingleOrDefaultAsync(l => l.Id == leagueId, ct);
        if (league is null) return null;

        // Seated in the order they joined, which keeps a round robin's schedule the same from one call to the next.
        var members = await db.LeagueMembers.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && m.Player.DeletedAt == null)
            .OrderBy(m => m.JoinedAt).ThenBy(m => m.PlayerId)
            .ToListAsync(ct);
        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId).ToListAsync(ct);
        var phaseIds = phases.Select(p => p.Id).ToList();
        var dated = await db.PhaseRounds.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId)).ToListAsync(ct);
        var all = await db.Matches.AsNoTracking()
            .Where(m => m.LeagueId == leagueId)
            .Select(m => new GameRow(m.Id, m.PhaseId, m.RoundNumber, m.Player1Id, m.Player2Id, m.Status, m.CreatedAt, m.SubmittedAt, m.ConfirmedAt, m.WinnerId))
            .ToListAsync(ct);
        var games = all.Where(g => g.Status != MatchStatus.Cancelled).ToList();
        var withGames = games.Select(m => (m.PhaseId, m.RoundNumber)).ToHashSet();
        var rounds = LeagueRounds(phases, dated, withGames);
        var now = DateTime.UtcNow;
        return new State(league, members, games, all.Where(g => g.Status == MatchStatus.Cancelled).ToList(), rounds,
            OpenSlots(rounds, withGames, now),
            SwissStart(league.UsesPhases, league.SwissFromPoints, league.SwissStartRound, rounds),
            SwissStart(league.UsesPhases, league.SwissFromPoints, null, rounds), now);
    }

    /// <summary>The last round before <paramref name="round"/> that has games; null when there is none.</summary>
    private static Slot? Previous(State s, Slot round) =>
        s.Rounds.LastOrDefault(r => r.LeagueRound < round.LeagueRound && s.GamesIn(r).Any());

    private static Func<int, int, int> Meetings(IEnumerable<GameRow> games)
    {
        var met = games.CountBy(m => Key(m.Player1Id, m.Player2Id)).ToDictionary();
        return (a, b) => met.GetValueOrDefault(Key(a, b));
    }

    private static PlannedRound Planned(State s, Slot r)
    {
        var games = s.GamesIn(r).OrderBy(g => g.Id).Select(g => (g.Player1Id, g.Player2Id)).ToList();
        var playing = games.SelectMany(g => new[] { g.Player1Id, g.Player2Id }).ToHashSet();
        var idle = s.Members.Where(m => !playing.Contains(m.PlayerId)).Select(m => m.PlayerId).ToList();
        return new PlannedRound(r, games, idle.Count == 1 ? idle[0] : null);
    }

    /// <summary>
    /// Byes in the given rounds: a current member who had joined by the time the round started and had no game in it.
    /// A game cancelled as not played still counts as a game for both players (neither had a bye); one cancelled
    /// because a player left gives the other a bye.
    /// </summary>
    private static Dictionary<int, int> Byes(State s, IEnumerable<Slot> rounds)
    {
        var current = s.Members.Select(m => m.PlayerId).ToHashSet();
        var byes = new Dictionary<int, int>();
        foreach (var round in rounds)
        {
            var games = s.GamesIn(round).Concat(s.Cancelled.Where(g => g.PhaseId == round.PhaseId && g.RoundNumber == round.RoundNumber
                && current.Contains(g.Player1Id) && current.Contains(g.Player2Id))).ToList();
            if (games.Count == 0) continue;
            var starts = round.StartsOn?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc) ?? games.Max(g => g.CreatedAt);
            var playing = games.SelectMany(g => new[] { g.Player1Id, g.Player2Id }).ToHashSet();
            foreach (var m in s.Members.Where(m => !playing.Contains(m.PlayerId) && m.JoinedAt <= starts))
            {
                byes[m.PlayerId] = byes.GetValueOrDefault(m.PlayerId) + 1;
            }
        }
        return byes;
    }

    private async Task SaveAsync(int leagueId, IEnumerable<PlannedRound> rounds, CancellationToken ct)
    {
        foreach (var round in rounds)
        {
            foreach (var (player1, player2) in round.Games)
            {
                db.Matches.Add(new Match
                {
                    LeagueId = leagueId,
                    PhaseId = round.Slot.PhaseId,
                    RoundNumber = round.Slot.RoundNumber,
                    Player1Id = player1,
                    Player2Id = player2,
                    Status = MatchStatus.Scheduled,
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Every round of the league in order (phase number, then round number), numbered through the league. A round is
    /// one with a PhaseRounds row or with games; rounds with games but no row (leagues set up with SQL) still count.
    /// </summary>
    public static List<Slot> LeagueRounds(IEnumerable<LeaguePhase> phases, IEnumerable<PhaseRound> dated, IEnumerable<(int PhaseId, int RoundNumber)> withGames)
    {
        var byPhase = phases.ToDictionary(p => p.Id);
        var dates = dated.Where(r => byPhase.ContainsKey(r.PhaseId)).ToDictionary(r => (r.PhaseId, r.RoundNumber));
        return dates.Keys.Union(withGames.Where(k => byPhase.ContainsKey(k.PhaseId)))
            .Select(k => (Key: k, Phase: byPhase[k.PhaseId], Dates: dates.GetValueOrDefault(k)))
            .OrderBy(x => x.Phase.PhaseNumber).ThenBy(x => x.Key.RoundNumber)
            .Select((x, i) => new Slot(x.Key.PhaseId, x.Phase.PhaseNumber, x.Key.RoundNumber, x.Phase.Status, x.Dates?.StartsOn, x.Dates?.PlayBy)
            {
                LeagueRound = i + 1,
                PointsLimit = x.Phase.PointsLimit,
            })
            .ToList();
    }

    /// <summary>
    /// The rounds that can still be paired, in order: after the last round that has games, in a phase that hasn't
    /// finished, and not past their deadline.
    /// </summary>
    public static List<Slot> OpenSlots(IReadOnlyList<Slot> leagueRounds, IReadOnlySet<(int PhaseId, int RoundNumber)> withGames, DateTime nowUtc)
    {
        var last = -1;
        for (var i = 0; i < leagueRounds.Count; i++)
        {
            if (withGames.Contains((leagueRounds[i].PhaseId, leagueRounds[i].RoundNumber))) last = i;
        }
        return leagueRounds.Skip(last + 1)
            .Where(s => s.PhaseStatus != PhaseStatus.Finished && (s.PlayBy is null || s.PlayBy > nowUtc))
            .ToList();
    }

    private static (int, int) Key(int a, int b) => (Math.Min(a, b), Math.Max(a, b));
}
