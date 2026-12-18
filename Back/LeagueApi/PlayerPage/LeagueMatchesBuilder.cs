using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.PlayerPage;

/// <summary>
/// Builds the Matches page: every game in a league, grouped by phase and round.
/// <list type="bullet">
/// <item>Only rounds that have started count (RoundStartNotices.StartOf): games drawn ahead of time aren't shown until
/// their round comes up.</item>
/// <item>The current round is the earliest started round of the active phase that still has a game without a
/// confirmed result. Once every game is in, the last round that started stays current until the next one starts.</item>
/// <item>History is every other started round of the league, newest first, except rounds of the current round's
/// phase after it.</item>
/// <item>Cancelled games and phases that haven't started are left out.</item>
/// </list>
/// </summary>
public static class LeagueMatchesBuilder
{
    public sealed class Data
    {
        public required League League { get; init; }
        public required List<LeaguePhase> Phases { get; init; }
        public required List<LeagueMember> Members { get; init; }
        public required Dictionary<int, string> Names { get; init; }
        public required List<Match> Matches { get; init; }
        public required List<MatchArmy> Armies { get; init; }
        public required List<PhaseRoster> Rosters { get; init; }
        public required List<PhaseRound> Rounds { get; init; }
    }

    /// <summary>Loads the league's games and what goes with them. Returns null if the league doesn't exist.</summary>
    public static async Task<Data?> LoadAsync(LeagueDbContext db, int leagueId, CancellationToken ct)
    {
        var league = await db.Leagues.AsNoTracking().SingleOrDefaultAsync(l => l.Id == leagueId, ct);
        if (league is null) return null;

        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId).ToListAsync(ct);
        var phaseIds = phases.Select(p => p.Id).ToList();
        var members = await db.LeagueMembers.AsNoTracking().Where(m => m.LeagueId == leagueId).ToListAsync(ct);
        var matches = await db.Matches.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && m.Status != MatchStatus.Cancelled).ToListAsync(ct);
        var matchIds = matches.Select(m => m.Id).ToList();
        // Names of members and of anyone who played here.
        var playerIds = members.Select(m => m.PlayerId)
            .Concat(matches.SelectMany(m => new[] { m.Player1Id, m.Player2Id })).Distinct().ToList();

        return new Data
        {
            League = league,
            Phases = phases,
            Members = members,
            Names = await db.Players.AsNoTracking().Where(p => playerIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct),
            Matches = matches,
            Armies = await db.MatchArmies.AsNoTracking().Where(a => matchIds.Contains(a.MatchId)).ToListAsync(ct),
            Rosters = await db.PhaseRosters.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId)).ToListAsync(ct),
            Rounds = await db.PhaseRounds.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId)).ToListAsync(ct),
        };
    }

    public static LeagueMatches Build(Data d, int? viewerId, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var phases = d.Phases.ToDictionary(p => p.Id);
        var active = d.Phases.FirstOrDefault(p => p.Status == PhaseStatus.Active);

        // Rounds that have started, in league order; a round drawn ahead stays out until it comes up.
        var started = d.Matches
            .Where(m => phases.TryGetValue(m.PhaseId, out var p) && p.Status != PhaseStatus.Upcoming)
            .GroupBy(m => (m.PhaseId, m.RoundNumber))
            .Where(g =>
            {
                var dates = RoundDates(d, g.Key.PhaseId, g.Key.RoundNumber);
                return now >= Services.RoundStartNotices.StartOf(dates?.StartsOn, dates?.PlayBy, d.League.RoundLengthDays,
                    g.Min(m => m.CreatedAt));
            })
            .OrderBy(g => phases[g.Key.PhaseId].PhaseNumber).ThenBy(g => g.Key.RoundNumber)
            .Select(g => g.Key)
            .ToList();
        var groups = d.Matches.GroupBy(m => (m.PhaseId, m.RoundNumber)).Where(g => started.Contains(g.Key))
            .ToDictionary(g => g.Key, g => g.ToList());

        // The earliest started round of the active phase still waiting on a result; else the last round that started,
        // finished, until the next one starts.
        (int PhaseId, int RoundNumber)? currentKey = active is null ? null
            : started.Where(k => k.PhaseId == active.Id && groups[k].Any(m => m.ConfirmedAt is null))
                  .Select(k => ((int, int)?)k).FirstOrDefault()
              ?? started.Select(k => ((int, int)?)k).LastOrDefault();

        CurrentRound? current = null;
        if (currentKey is (int cp, int cr))
        {
            var phase = phases[cp];
            var games = groups[(cp, cr)];
            var dates = RoundDates(d, cp, cr);
            current = new CurrentRound(phase.Id, phase.PhaseNumber, phase.Name, phase.PointsLimit, cr,
                dates?.StartsOn, dates?.PlayBy, Games(d, games, viewerId), Byes(d, games, dates, viewerId));
        }

        var history = groups
            .Where(g => !(currentKey is (int p, int c) && g.Key.PhaseId == p && g.Key.RoundNumber >= c))
            .OrderByDescending(g => phases[g.Key.PhaseId].PhaseNumber).ThenByDescending(g => g.Key.RoundNumber)
            .Select(g =>
            {
                var p = phases[g.Key.PhaseId];
                var dates = RoundDates(d, p.Id, g.Key.RoundNumber);
                return new MatchRound(p.Id, p.PhaseNumber, p.Name, p.PointsLimit, g.Key.RoundNumber,
                    dates?.StartsOn, dates?.PlayBy, Games(d, g.Value, viewerId), Byes(d, g.Value, dates, viewerId));
            })
            .ToList();

        var played = history.Sum(r => r.Matches.Count(m => m.State != "NotPlayed"));
        return new LeagueMatches(d.League.Id, d.League.Name, d.League.Status, current, history, played);
    }

    private static PhaseRound? RoundDates(Data d, int phaseId, int round) =>
        d.Rounds.FirstOrDefault(r => r.PhaseId == phaseId && r.RoundNumber == round);

    private static List<LeagueMatch> Games(Data d, List<Match> games, int? viewerId) =>
        games
            .OrderByDescending(m => viewerId is not null && (m.Player1Id == viewerId || m.Player2Id == viewerId))
            .ThenBy(m => m.Id)
            .Select(m => Game(d, m, viewerId))
            .ToList();

    private static LeagueMatch Game(Data d, Match m, int? viewerId)
    {
        var state = m.ConfirmedAt is not null ? "Confirmed"
            : m.Status == MatchStatus.Disputed ? "Disputed"
            : m.SubmittedAt is not null ? "AwaitingConfirmation"
            : "NotPlayed";
        var hasResult = state != "NotPlayed";
        var noShow = hasResult && m.ResultType == MatchResultType.NoShow;
        return new LeagueMatch(
            m.Id, state,
            IsMine: viewerId is not null && (m.Player1Id == viewerId || m.Player2Id == viewerId),
            NoShow: noShow,
            WinnerId: hasResult ? m.WinnerId : null,
            SubmittedById: m.SubmittedBy,
            PlayedAt: m.PlayedAt,
            AutoConfirmsAt: noShow && state == "AwaitingConfirmation"
                ? m.SubmittedAt + Services.MatchWorkflow.NoShowAutoConfirmAfter
                : null,
            BattleReportUrl: m.BattleReportUrl,
            Side(d, m, m.Player1Id, hasResult ? m.Player1VP : null, noShow, viewerId),
            Side(d, m, m.Player2Id, hasResult ? m.Player2VP : null, noShow, viewerId));
    }

    private static MatchSide Side(Data d, Match m, int playerId, int? vp, bool noShow, int? viewerId)
    {
        // The army taken to the game (copied when the result went in), else their roster for the phase.
        var army = d.Armies.FirstOrDefault(a => a.MatchId == m.Id && a.PlayerId == playerId);
        var roster = d.Rosters.FirstOrDefault(r => r.PhaseId == m.PhaseId && r.PlayerId == playerId);
        MatchRoster? list = army is not null
            ? new MatchRoster(army.Detachment, Clean(army.ListText), Clean(army.ListUrl), army.TotalPoints)
            : roster is not null
                ? new MatchRoster(roster.Detachment, Clean(roster.ListText), Clean(roster.ListUrl), roster.TotalPoints)
                : null;
        if (list is { ListText: null, ListUrl: null }) list = null;
        return new MatchSide(
            playerId, Name(d, playerId), playerId == viewerId,
            army?.Faction ?? roster?.Faction,
            army?.ForceDisposition ?? roster?.ForceDisposition,
            vp,
            noShow && m.NoShowPlayerId == playerId,
            list);
    }

    /// <summary>Members who had joined by the time the round started and have no game in it.</summary>
    private static List<PlayerRef> Byes(Data d, List<Match> games, PhaseRound? dates, int? viewerId)
    {
        var starts = dates?.StartsOn?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc) ?? games.Max(m => m.CreatedAt);
        var playing = games.SelectMany(m => new[] { m.Player1Id, m.Player2Id }).ToHashSet();
        return d.Members
            .Where(m => !playing.Contains(m.PlayerId) && m.JoinedAt <= starts)
            .Select(m => new PlayerRef(m.PlayerId, Name(d, m.PlayerId), m.PlayerId == viewerId))
            .OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string Name(Data d, int playerId) => d.Names.GetValueOrDefault(playerId, "Unknown player");

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
