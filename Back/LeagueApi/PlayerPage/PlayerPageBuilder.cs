using LeagueApi.Contracts;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;

namespace LeagueApi.PlayerPage;

/// <summary>
/// Turns loaded rows into what the Player page shows. No database access here, so it can be tested on its own.
/// viewerId is the signed-in player (null if they aren't a player). Edit/upload/submit/confirm flags are only
/// true when the viewer is looking at their own page — other people never see those buttons.
/// </summary>
public static class PlayerPageBuilder
{
    public static PhaseInfo ToInfo(LeaguePhase p) => new(
        p.Id, p.PhaseNumber, p.Name, p.PointsLimit, p.WinPoints, p.LossPoints, p.DrawPoints,
        p.MaxPaintPoints, p.EloKFactor, p.StartDate, p.EndDate, p.Status);

    public static LeagueDetail League(PlayerPageData d) => new(
        d.League.Id, d.League.Name, d.League.Description, d.League.GameSystem, d.League.Status,
        d.League.StartDate, d.League.EndDate, d.League.StartingElo, d.League.NoShowWinnerScore,
        d.ActivePhase?.Id, d.Phases.Select(ToInfo).ToList(), d.League.UsesPhases, CurrentRound(d));

    /// <summary>The active phase's round being played: the first whose deadline hasn't passed, else its last.</summary>
    public static RoundInfo? CurrentRound(PlayerPageData d, DateTime? now = null)
    {
        var active = d.ActivePhase;
        if (active is null) return null;
        var rounds = d.Rounds.Where(r => r.PhaseId == active.Id).OrderBy(r => r.RoundNumber).ToList();
        if (rounds.Count == 0) return null;
        var at = now ?? DateTime.UtcNow;
        // A round without a deadline (set up with SQL) counts as still open.
        var round = rounds.FirstOrDefault(r => r.PlayBy is null || r.PlayBy >= at) ?? rounds[^1];
        return new RoundInfo(round.RoundNumber, rounds.Count, round.StartsOn, round.PlayBy);
    }

    /// <summary>
    /// The start date of the league's next round that hasn't started yet, in any phase (rounds in league order), for
    /// My leagues' "Next up" when you aren't paired. Null when every round has started or the next has no start date.
    /// </summary>
    public static DateOnly? NextRoundStartsOn(PlayerPageData d, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var phaseNumbers = d.Phases.ToDictionary(p => p.Id, p => p.PhaseNumber);
        return d.Rounds
            .Where(r => phaseNumbers.ContainsKey(r.PhaseId) && (r.StartsOn is not null || r.PlayBy is not null))
            .Where(r => now < Services.RoundStartNotices.StartOf(r.StartsOn, r.PlayBy, d.League.RoundLengthDays, DateTime.MaxValue))
            .OrderBy(r => phaseNumbers[r.PhaseId]).ThenBy(r => r.RoundNumber)
            .Select(r => r.StartsOn)
            .FirstOrDefault();
    }

    public static List<PlayerListItem> Players(PlayerPageData d, int? viewerId) =>
        d.Members
            .Select(m =>
            {
                var s = d.Standings.FirstOrDefault(r => r.PlayerId == m.PlayerId);
                return new PlayerListItem(
                    m.PlayerId, Name(d, m.PlayerId), Faction(d, m.PlayerId, d.ActivePhase?.Id), Disposition(d, m.PlayerId, d.ActivePhase?.Id),
                    m.CurrentElo, s?.TotalPoints ?? 0, s?.Position ?? 0, m.Role, m.PlayerId == viewerId,
                    ListRecord(d, m.PlayerId));
            })
            .OrderBy(p => p.Position == 0 ? int.MaxValue : p.Position)
            .ThenBy(p => p.DisplayName)
            .ToList();

    /// <summary>
    /// W–L–D over the whole league from vw_PlayerRecord, counted like the Player page:
    /// a win by default is a win, missing a game is a loss.
    /// </summary>
    private static PlayerRecord ListRecord(PlayerPageData d, int playerId)
    {
        var rows = d.Records.Where(r => r.PlayerId == playerId).ToList();
        int wins = rows.Sum(r => r.Wins + r.WinsByDefault), losses = rows.Sum(r => r.Losses + r.NoShows), draws = rows.Sum(r => r.Draws);
        return new PlayerRecord(wins + losses + draws, wins, losses, draws, rows.Sum(r => r.WinsByDefault));
    }

    // ---------------------------------------------------------------- summary

    public static PlayerSummary Summary(PlayerPageData d, int playerId, int? viewerId, string? avatarUrl)
    {
        var isMe = playerId == viewerId;
        var member = d.Members.Single(m => m.PlayerId == playerId);
        var standing = d.Standings.FirstOrDefault(s => s.PlayerId == playerId);
        var active = d.ActivePhase;
        var confirmed = Confirmed(d.Matches).ToList();

        var record = new PlayerRecord(
            confirmed.Count,
            confirmed.Count(m => m.WinnerId == playerId),
            confirmed.Count(m => m.WinnerId is not null && m.WinnerId != playerId),
            confirmed.Count(m => m.WinnerId is null),
            confirmed.Count(m => m.ResultType == MatchResultType.NoShow && m.WinnerId == playerId));

        var peak = d.Ratings.Select(r => r.RatingAfter).Append(d.League.StartingElo).Max();
        var changeThisPhase = active is null ? 0 : Math.Round(d.Ratings.Where(r => r.PhaseId == active.Id).Sum(r => r.Delta), 2);

        var roster = active is null ? null : d.Rosters.FirstOrDefault(r => r.PhaseId == active.Id && r.PlayerId == playerId);
        var rosterLock = RosterLockFor(d, playerId, isMe);

        var startedPhaseIds = d.Phases.Where(p => p.Status != PhaseStatus.Upcoming).Select(p => p.Id).ToHashSet();
        var glance = new AtAGlance(
            new RosterStatus(rosterLock.CanEdit, rosterLock.Reason),
            roster?.TotalPoints,
            active?.PointsLimit,
            // A league without phases has no painting.
            !d.League.UsesPhases ? "" : active is null ? "No active phase" : PaintStatus(d, active.Id),
            d.PaintPoints.Where(p => startedPhaseIds.Contains(p.PhaseId)).Sum(p => p.PointsAwarded),
            d.League.UsesPhases ? d.Phases.Where(p => startedPhaseIds.Contains(p.Id)).Sum(p => p.MaxPaintPoints) : 0);

        var adjustments = d.Adjustments
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new PointAdjustmentItem(
                a.Id, a.Points, a.Reason, a.PhaseId, d.Phases.FirstOrDefault(p => p.Id == a.PhaseId)?.Name ?? "",
                d.PlayerNames.GetValueOrDefault(a.IssuedBy, "League admin"),
                d.Members.FirstOrDefault(m => m.PlayerId == a.IssuedBy)?.Role.ToString() ?? "Admin",
                a.CreatedAt, a.MatchId))
            .ToList();

        return new PlayerSummary(
            playerId, Name(d, playerId), avatarUrl, member.Role, isMe,
            Faction(d, playerId, active?.Id), Disposition(d, playerId, active?.Id),
            member.CurrentElo, changeThisPhase, peak,
            standing?.Position ?? 0, d.Members.Count,
            new LeaguePointsBreakdown(standing?.TotalPoints ?? 0, standing?.MatchPoints ?? 0, standing?.PaintPoints ?? 0, standing?.AdjustmentPoints ?? 0),
            record,
            active is null ? null : ToInfo(active),
            active is null ? 0 : confirmed.Count(m => m.PhaseId == active.Id),
            glance,
            adjustments);
    }

    // ---------------------------------------------------------------- Elo chart

    public static EloHistory Elo(PlayerPageData d, int playerId)
    {
        var points = new List<EloPoint> { new(0, null, null, null, null, null, d.League.StartingElo, 0, false) };
        var elo = d.League.StartingElo;
        foreach (var m in Confirmed(d.Matches))
        {
            var rating = d.Ratings.FirstOrDefault(r => r.MatchId == m.Id);
            var delta = rating?.Delta ?? 0;      // no-shows don't change Elo: a flat point
            if (rating is not null) elo = rating.RatingAfter;
            var mine = Side(m, playerId);
            points.Add(new EloPoint(points.Count, m.Id, m.PhaseId, m.PlayedAt ?? m.ConfirmedAt, Name(d, mine.OpponentId),
                mine.Result, elo, delta, m.ResultType == MatchResultType.NoShow));
        }

        var bands = d.Phases
            .Select(p => (Phase: p, Indexes: points.Where(x => x.PhaseId == p.Id).Select(x => x.Index).ToList()))
            .Where(x => x.Indexes.Count > 0)
            .Select(x => new EloPhaseBand(x.Phase.Id, x.Phase.PhaseNumber, x.Phase.Name, x.Phase.EloKFactor, x.Indexes.Min(), x.Indexes.Max()))
            .ToList();

        return new EloHistory(d.League.StartingElo, points, bands);
    }

    // ---------------------------------------------------------------- Matches tab

    public static PlayerMatches Matches(PlayerPageData d, int playerId, int? viewerId, DateTime? nowUtc = null)
    {
        var isMe = playerId == viewerId;
        var active = d.ActivePhase;
        var now = nowUtc ?? DateTime.UtcNow;

        // The earliest game still to play in a round that has started (games drawn ahead wait for their round).
        NextUpMatch? nextUp = null;
        var next = active is null ? null : d.Matches
            .Where(m => m.PhaseId == active.Id && m.Status == MatchStatus.Scheduled && m.SubmittedAt is null)
            .Where(m =>
            {
                var dates = d.Rounds.FirstOrDefault(r => r.PhaseId == m.PhaseId && r.RoundNumber == m.RoundNumber);
                return now >= Services.RoundStartNotices.StartOf(dates?.StartsOn, dates?.PlayBy, d.League.RoundLengthDays, m.CreatedAt);
            })
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .FirstOrDefault();
        if (next is not null)
        {
            var opponentId = next.Player1Id == playerId ? next.Player2Id : next.Player1Id;
            nextUp = new NextUpMatch(next.Id, active!.Id, active.Name, active.PointsLimit,
                opponentId, Name(d, opponentId), Faction(d, opponentId, active.Id), Disposition(d, opponentId, active.Id),
                Disposition(d, playerId, active.Id), isMe);
        }

        var submitted = d.Matches.Where(m => m.SubmittedAt is not null && m.Status != MatchStatus.Cancelled).ToList();
        var phases = d.Phases
            .Where(p => submitted.Any(m => m.PhaseId == p.Id))
            .OrderByDescending(p => p.PhaseNumber)
            .Select(p =>
            {
                var rows = submitted.Where(m => m.PhaseId == p.Id)
                    .OrderByDescending(m => m.PlayedAt ?? m.SubmittedAt).ThenByDescending(m => m.Id)
                    .Select(m => Row(d, m, playerId, isMe))
                    .ToList();
                var counted = rows.Where(r => r.Status == "Confirmed").ToList();
                return new PhaseMatches(p.Id, p.PhaseNumber, p.Name, p.PointsLimit, p.Status,
                    counted.Count(r => r.Result == "W"), counted.Count(r => r.Result == "L"), counted.Count(r => r.Result == "D"),
                    counted.Sum(r => r.LeaguePoints ?? 0),
                    Math.Round(counted.Sum(r => r.EloDelta ?? 0), 2),
                    rows);
            })
            .ToList();

        return new PlayerMatches(nextUp, phases);
    }

    private static MatchRow Row(PlayerPageData d, Match m, int playerId, bool isMe)
    {
        var side = Side(m, playerId);
        var status = m.ConfirmedAt is not null ? "Confirmed" : m.Status == MatchStatus.Disputed ? "Disputed" : "AwaitingConfirmation";
        var opponentArmy = d.Armies.FirstOrDefault(a => a.MatchId == m.Id && a.PlayerId == side.OpponentId);
        var myArmy = d.Armies.FirstOrDefault(a => a.MatchId == m.Id && a.PlayerId == playerId);
        var opponentFaction = opponentArmy?.Faction ?? Faction(d, side.OpponentId, m.PhaseId);
        var noShow = m.ResultType == MatchResultType.NoShow;
        return new MatchRow(
            m.Id, m.PlayedAt, side.OpponentId, Name(d, side.OpponentId), opponentFaction,
            opponentArmy?.ForceDisposition, myArmy?.ForceDisposition,
            side.Result, side.MyVp, side.OpponentVp,
            d.Ratings.FirstOrDefault(r => r.MatchId == m.Id)?.Delta,
            side.MyLp, m.BattleReportUrl, status,
            noShow, noShow && m.NoShowPlayerId == playerId,
            m.SubmittedBy == playerId,
            CanConfirm: isMe && status == "AwaitingConfirmation" && m.SubmittedBy != playerId,
            AutoConfirmsAt: noShow && status == "AwaitingConfirmation" ? m.SubmittedAt + Services.MatchWorkflow.NoShowAutoConfirmAfter : null);
    }

    // ---------------------------------------------------------------- Roster tab

    public static PlayerRosters Rosters(PlayerPageData d, int playerId, int? viewerId)
    {
        var isMe = playerId == viewerId;
        var active = d.ActivePhase;
        var roster = active is null ? null : d.Rosters.FirstOrDefault(r => r.PhaseId == active.Id && r.PlayerId == playerId);
        var latest = roster ?? LatestRoster(d, playerId);
        var rosterLock = RosterLockFor(d, playerId, isMe);

        var current = new CurrentRoster(
            roster?.Faction, roster?.ForceDisposition, roster?.ListText, roster?.ListUrl, roster?.TotalPoints, active?.PointsLimit,
            active?.Id, active?.Name, roster?.UpdatedAt,
            CanEdit: isMe && rosterLock.CanEdit, LockReason: rosterLock.Reason);

        // Lists actually taken to league games (MatchArmies), most recently used first.
        var used = d.Matches.Where(m => m.SubmittedAt is not null && m.Status != MatchStatus.Cancelled).ToDictionary(m => m.Id);
        var history = d.Armies
            .Where(a => a.PlayerId == playerId && used.ContainsKey(a.MatchId))
            .GroupBy(a => (a.Faction, a.ForceDisposition, Text: Clean(a.ListText), Url: Clean(a.ListUrl), a.TotalPoints))
            .Select(g =>
            {
                var games = g.Select(a => used[a.MatchId]).ToList();
                var dates = games.Select(m => m.PlayedAt ?? m.SubmittedAt).ToList();
                var phaseNames = d.Phases.Where(p => games.Any(m => m.PhaseId == p.Id)).Select(p => p.Name).ToList();
                var isCurrent = latest is not null && latest.Faction == g.Key.Faction && latest.ForceDisposition == g.Key.ForceDisposition
                                && Clean(latest.ListText) == g.Key.Text
                                && Clean(latest.ListUrl) == g.Key.Url && latest.TotalPoints == g.Key.TotalPoints;
                return new UsedRoster(g.Key.Faction, g.Key.ForceDisposition, g.Key.Text, g.Key.Url, g.Key.TotalPoints, phaseNames,
                    dates.Min(), dates.Max(), isCurrent ? "Current" : "Retired");
            })
            .OrderByDescending(r => r.LastUsed)
            .ToList();

        return new PlayerRosters(current, history);
    }

    // ---------------------------------------------------------------- Painting tab

    public static List<PaintPhase> Painting(PlayerPageData d, int playerId, int? viewerId)
    {
        if (!d.League.UsesPhases) return [];   // a league without phases has no painting
        var isMe = playerId == viewerId;
        return d.Phases
            .Where(p => p.Status != PhaseStatus.Upcoming)
            .OrderByDescending(p => p.PhaseNumber)
            .Select(p =>
            {
                var s = d.PaintSubmissions.FirstOrDefault(x => x.PhaseId == p.Id);
                var award = d.PaintPoints.FirstOrDefault(x => x.PhaseId == p.Id);
                DateTime? closes = d.PhaseEnds.TryGetValue(p.Id, out var end) ? end : null;
                return new PaintPhase(p.Id, p.PhaseNumber, p.Name, p.PointsLimit, p.Status,
                    PhotoOf(s?.BeforePhotoId, s?.BeforeAt), PhotoOf(s?.AfterPhotoId, s?.AfterAt),
                    award?.PointsAwarded, p.MaxPaintPoints, award?.Notes,
                    PaintStatus(d, p.Id),
                    // The same rule PaintingController checks on upload.
                    CanUpload: isMe && p.Status == PhaseStatus.Active && award is null &&
                               (closes is null || DateTime.UtcNow <= closes),
                    UploadsCloseAt: closes);
            })
            .ToList();
    }

    public static string PhotoUrl(Guid id) => $"/api/photos/{id}";

    private static PaintPhoto? PhotoOf(Guid? id, DateTime? at) => id is Guid g ? new PaintPhoto(g, PhotoUrl(g), at) : null;

    private static string PaintStatus(PlayerPageData d, int phaseId)
    {
        if (d.PaintPoints.Any(p => p.PhaseId == phaseId)) return "Points awarded";
        var s = d.PaintSubmissions.FirstOrDefault(x => x.PhaseId == phaseId);
        if (s?.AfterPhotoId is not null) return "Awaiting review";
        if (s?.BeforePhotoId is not null) return "In progress";
        // The before photo comes first: in the active phase it's the thing to do next.
        var phase = d.Phases.FirstOrDefault(p => p.Id == phaseId);
        return phase?.Status == PhaseStatus.Active ? "Before photo needed" : "No photos";
    }

    // ---------------------------------------------------------------- helpers

    private static RosterRules.RosterLock RosterLockFor(PlayerPageData d, int playerId, bool isMe)
    {
        var active = d.ActivePhase;
        if (active is null) return new(false, d.League.UsesPhases ? "No phase is active." : "The league isn't running.");
        var roster = d.Rosters.FirstOrDefault(r => r.PhaseId == active.Id && r.PlayerId == playerId);
        var result = RosterRules.Evaluate(playerId, active, roster, d.Matches.Where(m => m.PhaseId == active.Id));
        // The reason is written to the owner ("your last game…"); other people just see locked / open.
        return isMe ? result : new(false, result.CanEdit ? "Open for changes" : "Locked");
    }

    private static IEnumerable<Match> Confirmed(IEnumerable<Match> matches) =>
        matches.Where(m => m.ConfirmedAt is not null && m.Status != MatchStatus.Cancelled)
            .OrderBy(m => m.PlayedAt ?? m.ConfirmedAt).ThenBy(m => m.Id);

    private readonly record struct MySide(int OpponentId, int MyVp, int OpponentVp, int? MyLp, string Result);

    private static MySide Side(Match m, int playerId)
    {
        var p1 = m.Player1Id == playerId;
        var result = m.WinnerId is null ? "D" : m.WinnerId == playerId ? "W" : "L";
        return new MySide(p1 ? m.Player2Id : m.Player1Id,
            (p1 ? m.Player1VP : m.Player2VP) ?? 0, (p1 ? m.Player2VP : m.Player1VP) ?? 0,
            p1 ? m.Player1LP : m.Player2LP, result);
    }

    private static string Name(PlayerPageData d, int playerId) => d.PlayerNames.GetValueOrDefault(playerId, "Unknown player");

    private static PhaseRoster? LatestRoster(PlayerPageData d, int playerId) =>
        d.Rosters.Where(r => r.PlayerId == playerId)
            .OrderByDescending(r => d.Phases.FirstOrDefault(p => p.Id == r.PhaseId)?.PhaseNumber ?? 0)
            .FirstOrDefault();

    /// <summary>The player's faction in the given phase, or in their most recent roster.</summary>
    private static string? Faction(PlayerPageData d, int playerId, int? phaseId) =>
        (phaseId is null ? null : d.Rosters.FirstOrDefault(r => r.PhaseId == phaseId && r.PlayerId == playerId)?.Faction)
        ?? LatestRoster(d, playerId)?.Faction;

    /// <summary>The player's usual Force Disposition in the given phase, or in their most recent roster.</summary>
    private static ForceDisposition? Disposition(PlayerPageData d, int playerId, int? phaseId) =>
        (phaseId is null ? null : d.Rosters.FirstOrDefault(r => r.PhaseId == phaseId && r.PlayerId == playerId))?.ForceDisposition
        ?? LatestRoster(d, playerId)?.ForceDisposition;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
