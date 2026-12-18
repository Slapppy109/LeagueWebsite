using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>
/// The life of a match result:
///   1. One player submits the score (SubmitResultAsync) or reports that the opponent didn't show (ReportNoShowAsync).
///      League points are worked out from the phase's rules and stored on the match; both players' current
///      rosters are copied into MatchArmies; the opponent gets an in-app notification to confirm.
///   2. The opponent confirms (ConfirmAsync) or disputes (DisputeAsync). A no-show confirms itself after 48 hours
///      (NoShowAutoConfirmService). Confirming locks the result and applies Elo (not for no-shows).
/// </summary>
public class MatchWorkflow(LeagueDbContext db, ILogger<MatchWorkflow> logger)
{
    public static readonly TimeSpan NoShowAutoConfirmAfter = TimeSpan.FromHours(48);

    /// <summary>myDisposition / opponentDisposition: picked for this battle; each defaults to that player's roster.</summary>
    public async Task<StepResult> SubmitResultAsync(int matchId, int callerId, int myVp, int opponentVp, string? battleReportUrl, CancellationToken ct,
        ForceDisposition? myDisposition = null, ForceDisposition? opponentDisposition = null)
    {
        if (myVp is < 0 or > 100 || opponentVp is < 0 or > 100)
            return StepResult.Invalid("Victory points must be whole numbers from 0 to 100.");
        battleReportUrl = string.IsNullOrWhiteSpace(battleReportUrl) ? null : battleReportUrl.Trim();
        if (battleReportUrl is not null)
        {
            battleReportUrl = Links.NormalizeHttps(battleReportUrl);
            if (battleReportUrl is null) return StepResult.Invalid("The battle report link must be a web address starting with https://");
        }

        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        var check = CheckCanSubmit(match, callerId);
        if (!check.Ok) return check;
        if (!await RoundStartedAsync(match!, ct)) return StepResult.Conflict(RoundNotStarted);

        var phase = await db.LeaguePhases.SingleAsync(p => p.Id == match!.PhaseId, ct);
        var now = DateTime.UtcNow;
        var callerIsPlayer1 = match!.Player1Id == callerId;
        var outcome = MatchScoring.OutcomeFor(myVp, opponentVp);
        var opponentId = callerIsPlayer1 ? match.Player2Id : match.Player1Id;

        match.Player1VP = callerIsPlayer1 ? myVp : opponentVp;
        match.Player2VP = callerIsPlayer1 ? opponentVp : myVp;
        match.WinnerId = outcome == Outcome.Win ? callerId : outcome == Outcome.Loss ? opponentId : null;
        var myLp = MatchScoring.LeaguePoints(phase, outcome);
        var opponentLp = MatchScoring.LeaguePoints(phase, outcome == Outcome.Win ? Outcome.Loss : outcome == Outcome.Loss ? Outcome.Win : Outcome.Draw);
        match.Player1LP = callerIsPlayer1 ? myLp : opponentLp;
        match.Player2LP = callerIsPlayer1 ? opponentLp : myLp;
        match.ResultType = MatchResultType.Played;
        match.NoShowPlayerId = null;
        match.Status = MatchStatus.Played;
        match.PlayedAt = now;
        match.SubmittedBy = callerId;
        match.SubmittedAt = now;
        match.BattleReportUrl = battleReportUrl;

        await SnapshotArmiesAsync(match, ct, new Dictionary<int, ForceDisposition?>
        {
            [callerId] = myDisposition,
            [opponentId] = opponentDisposition
        });

        var callerName = await PlayerNameAsync(callerId, ct);
        db.Notifications.Add(new Notification
        {
            RecipientPlayerId = opponentId,
            LeagueId = match.LeagueId,
            PhaseId = match.PhaseId,
            MatchId = match.Id,
            Type = "MatchConfirmationRequested",
            Message = $"{callerName} submitted your game: {callerName} {myVp} – {opponentVp} you. Please confirm or dispute it.",
            ActionRequired = true,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        return StepResult.Success;
    }

    public async Task<StepResult> ReportNoShowAsync(int matchId, int callerId, CancellationToken ct)
    {
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        var check = CheckCanSubmit(match, callerId);
        if (!check.Ok) return check;
        if (!await RoundStartedAsync(match!, ct)) return StepResult.Conflict(RoundNotStarted);

        var phase = await db.LeaguePhases.SingleAsync(p => p.Id == match!.PhaseId, ct);
        var league = await db.Leagues.SingleAsync(l => l.Id == match!.LeagueId, ct);
        var now = DateTime.UtcNow;
        var callerIsPlayer1 = match!.Player1Id == callerId;
        var absentId = callerIsPlayer1 ? match.Player2Id : match.Player1Id;

        // Present player: the league's no-show score (80) and normal win LP. Absent player: 0 and 0. Elo is skipped.
        match.Player1VP = callerIsPlayer1 ? league.NoShowWinnerScore : 0;
        match.Player2VP = callerIsPlayer1 ? 0 : league.NoShowWinnerScore;
        match.Player1LP = callerIsPlayer1 ? phase.WinPoints : 0;
        match.Player2LP = callerIsPlayer1 ? 0 : phase.WinPoints;
        match.WinnerId = callerId;
        match.ResultType = MatchResultType.NoShow;
        match.NoShowPlayerId = absentId;
        match.Status = MatchStatus.Played;
        match.PlayedAt = now;
        match.SubmittedBy = callerId;
        match.SubmittedAt = now;
        match.BattleReportUrl = null;

        var callerName = await PlayerNameAsync(callerId, ct);
        db.Notifications.Add(new Notification
        {
            RecipientPlayerId = absentId,
            LeagueId = match.LeagueId,
            PhaseId = match.PhaseId,
            MatchId = match.Id,
            Type = "MatchNoShowReported",
            Message = $"{callerName} reported that you didn't show up for your game. It confirms automatically in 48 hours unless you dispute it.",
            ActionRequired = true,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        return StepResult.Success;
    }

    /// <summary>
    /// A league manager records that <paramref name="absentId"/> didn't turn up for a game nobody has entered yet. Scored
    /// like a player's no-show report (the other player wins by the league's no-show score), but confirmed at once by
    /// the manager, so nothing waits 48 hours. Elo is skipped, as for every no-show. Callers check the manager.
    /// </summary>
    public async Task<StepResult> RecordNoShowAsync(int matchId, int absentId, int managerId, CancellationToken ct)
    {
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        if (match is null) return StepResult.NotFound("Match not found.");
        if (absentId != match.Player1Id && absentId != match.Player2Id) return StepResult.Invalid("Choose one of the two players in this game.");
        if (match.Status == MatchStatus.Cancelled) return StepResult.Conflict("This game was cancelled.");
        if (match.ConfirmedAt is not null || match.SubmittedAt is not null)
            return StepResult.Conflict("A result has already been entered for this game.");

        var phase = await db.LeaguePhases.SingleAsync(p => p.Id == match.PhaseId, ct);
        var league = await db.Leagues.SingleAsync(l => l.Id == match.LeagueId, ct);
        if (!await RoundStartedAsync(match, ct)) return StepResult.Conflict(RoundNotStarted);
        var now = DateTime.UtcNow;

        var presentIsPlayer1 = match.Player2Id == absentId;
        var presentId = presentIsPlayer1 ? match.Player1Id : match.Player2Id;
        match.Player1VP = presentIsPlayer1 ? league.NoShowWinnerScore : 0;
        match.Player2VP = presentIsPlayer1 ? 0 : league.NoShowWinnerScore;
        match.Player1LP = presentIsPlayer1 ? phase.WinPoints : 0;
        match.Player2LP = presentIsPlayer1 ? 0 : phase.WinPoints;
        match.WinnerId = presentId;
        match.ResultType = MatchResultType.NoShow;
        match.NoShowPlayerId = absentId;
        match.Status = MatchStatus.Played;
        match.PlayedAt = now;
        match.SubmittedBy = managerId;
        match.SubmittedAt = now;
        match.ConfirmedBy = managerId;
        match.ConfirmedAt = now;
        match.AutoConfirmed = false;
        match.BattleReportUrl = null;
        await ResolvePendingNotificationsAsync(match.Id, now, ct);

        var manager = await PlayerNameAsync(managerId, ct);
        var absent = await PlayerNameAsync(absentId, ct);
        var present = await PlayerNameAsync(presentId, ct);
        foreach (var (player, message) in new[]
        {
            (absentId, $"{manager} recorded that you didn't show up for your game against {present}: {present} wins {league.NoShowWinnerScore}–0."),
            (presentId, $"{manager} recorded that {absent} didn't show up for your game: you win {league.NoShowWinnerScore}–0."),
        })
        {
            db.Notifications.Add(new Notification
            {
                RecipientPlayerId = player, LeagueId = match.LeagueId, PhaseId = match.PhaseId, MatchId = match.Id,
                Type = NoShowRecordedType, Message = message, CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);
        return StepResult.Success;
    }

    public const string NoShowRecordedType = "MatchNoShowRecorded";
    public const string DisputeSettledType = "MatchDisputeSettled";
    public const int MaxDisputeReason = 500;
    public const int MaxSettleMessage = 280;

    /// <summary>How a manager settles a disputed result.</summary>
    public enum Remedy
    {
        /// <summary>The result stands as entered (score or no-show report).</summary>
        Keep,
        /// <summary>A new score; league points and Elo are worked out from it.</summary>
        Change,
        /// <summary>One player didn't turn up: the other wins by the league's no-show score, no Elo.</summary>
        NoShow,
        /// <summary>Cancelled as not played: no league points, no Elo; still the players' game for the round.</summary>
        Void,
    }

    /// <summary>
    /// A league manager settles a disputed result (callers check the manager). Keep, Change and NoShow lock the result
    /// as confirmed by the manager (Elo applies to played games); Void cancels the game. Both players are told, with the
    /// manager's message if there is one. The dispute's who, when and why stay on the match.
    /// </summary>
    public async Task<StepResult> SettleDisputeAsync(int matchId, int managerId, Remedy remedy, int? player1Vp, int? player2Vp,
        int? absentId, string? message, CancellationToken ct)
    {
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > MaxSettleMessage }) return StepResult.Invalid($"Keep the message to {MaxSettleMessage} characters.");
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        if (match is null) return StepResult.NotFound("Match not found.");
        if (match.Status != MatchStatus.Disputed || match.ConfirmedAt is not null) return StepResult.Conflict("This game isn't disputed.");
        if (remedy == Remedy.Change && (player1Vp is not (>= 0 and <= 100) || player2Vp is not (>= 0 and <= 100)))
            return StepResult.Invalid("Victory points must be whole numbers from 0 to 100.");
        if (remedy == Remedy.NoShow && absentId != match.Player1Id && absentId != match.Player2Id)
            return StepResult.Invalid("Choose one of the two players in this game.");

        var phase = await db.LeaguePhases.SingleAsync(p => p.Id == match.PhaseId, ct);
        var league = await db.Leagues.SingleAsync(l => l.Id == match.LeagueId, ct);
        var p1 = await PlayerNameAsync(match.Player1Id, ct);
        var p2 = await PlayerNameAsync(match.Player2Id, ct);
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        string outcome;
        if (remedy == Remedy.Void)
        {
            match.Status = MatchStatus.Cancelled;
            match.Notes = "Voided by a league manager after a dispute.";
            match.Player1VP = null;
            match.Player2VP = null;
            match.Player1LP = null;
            match.Player2LP = null;
            match.WinnerId = null;
            match.ResultType = MatchResultType.Played;
            match.NoShowPlayerId = null;
            outcome = "the game was voided: no league points and no Elo for either player";
        }
        else
        {
            if (remedy == Remedy.Change)
            {
                if (match.ResultType == MatchResultType.NoShow) await SnapshotArmiesAsync(match, ct);   // a no-show has no armies yet
                var result = MatchScoring.OutcomeFor(player1Vp!.Value, player2Vp!.Value);
                match.Player1VP = player1Vp;
                match.Player2VP = player2Vp;
                match.WinnerId = result == Outcome.Win ? match.Player1Id : result == Outcome.Loss ? match.Player2Id : null;
                match.Player1LP = MatchScoring.LeaguePoints(phase, result);
                match.Player2LP = MatchScoring.LeaguePoints(phase, result == Outcome.Win ? Outcome.Loss : result == Outcome.Loss ? Outcome.Win : Outcome.Draw);
                match.ResultType = MatchResultType.Played;
                match.NoShowPlayerId = null;
                outcome = $"the result is now {p1} {player1Vp} – {player2Vp} {p2}";
            }
            else if (remedy == Remedy.NoShow)
            {
                var presentIsPlayer1 = match.Player2Id == absentId;
                match.Player1VP = presentIsPlayer1 ? league.NoShowWinnerScore : 0;
                match.Player2VP = presentIsPlayer1 ? 0 : league.NoShowWinnerScore;
                match.Player1LP = presentIsPlayer1 ? phase.WinPoints : 0;
                match.Player2LP = presentIsPlayer1 ? 0 : phase.WinPoints;
                match.WinnerId = presentIsPlayer1 ? match.Player1Id : match.Player2Id;
                match.ResultType = MatchResultType.NoShow;
                match.NoShowPlayerId = absentId;
                outcome = $"{(presentIsPlayer1 ? p2 : p1)} didn't show up, so {(presentIsPlayer1 ? p1 : p2)} wins {league.NoShowWinnerScore}–0";
            }
            else
            {
                outcome = match.ResultType == MatchResultType.NoShow
                    ? $"the no-show report stands: {(match.NoShowPlayerId == match.Player1Id ? p2 : p1)} wins {league.NoShowWinnerScore}–0"
                    : $"the result stands as entered: {p1} {match.Player1VP} – {match.Player2VP} {p2}";
            }
            match.Status = MatchStatus.Played;
            await LockResultAsync(match, managerId, now, ct);
        }

        await ResolvePendingNotificationsAsync(match.Id, now, ct);
        var manager = await PlayerNameAsync(managerId, ct);
        foreach (var player in new[] { match.Player1Id, match.Player2Id })
        {
            db.Notifications.Add(new Notification
            {
                RecipientPlayerId = player, LeagueId = match.LeagueId, PhaseId = match.PhaseId, MatchId = match.Id,
                Type = DisputeSettledType, CreatedAt = now,
                Message = $"{manager} settled the dispute about your game: {outcome}." + (message is null ? "" : $" {manager}: \"{message}\"")
            });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return StepResult.Success;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>
    /// Confirms a submitted result. callerId null = confirmed automatically: a no-show after 48 hours, a result
    /// that was waiting on a player whose account was deleted (AdminController.DeletePlayer), or one still open when
    /// its round ended (MatchPairing); <paramref name="autoMessage"/> then tells the submitter why.
    /// </summary>
    public async Task<StepResult> ConfirmAsync(int matchId, int? callerId, CancellationToken ct, string? autoMessage = null)
    {
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        if (match is null) return StepResult.NotFound("Match not found.");
        if (match.ConfirmedAt is not null) return StepResult.Conflict("This result is already confirmed.");
        if (match.SubmittedAt is null) return StepResult.Conflict("No result has been submitted yet.");
        if (match.Status == MatchStatus.Disputed) return StepResult.Conflict("This result is disputed. A league manager needs to settle it.");
        if (callerId is int id)
        {
            if (id != match.Player1Id && id != match.Player2Id) return StepResult.Forbidden("Only the players in this game can confirm it.");
            if (id == match.SubmittedBy) return StepResult.Forbidden("Your opponent has to confirm the result you submitted.");
        }

        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockResultAsync(match, callerId, now, ct);

        await ResolvePendingNotificationsAsync(match.Id, now, ct);
        if (match.SubmittedBy is int submitter)
        {
            var confirmer = callerId is int c ? await PlayerNameAsync(c, ct) : null;
            db.Notifications.Add(new Notification
            {
                RecipientPlayerId = submitter,
                LeagueId = match.LeagueId,
                PhaseId = match.PhaseId,
                MatchId = match.Id,
                Type = "MatchConfirmed",
                Message = confirmer is not null
                    ? $"{confirmer} confirmed your result."
                    : autoMessage is not null ? autoMessage
                    : match.ResultType == MatchResultType.NoShow && match.SubmittedAt <= now - NoShowAutoConfirmAfter
                        ? "Your no-show report was confirmed automatically after 48 hours."
                        : "Your result was confirmed automatically: your opponent's account was deleted.",
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return StepResult.Success;
    }

    public async Task<StepResult> DisputeAsync(int matchId, int callerId, string? reason, CancellationToken ct)
    {
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId, ct);
        if (match is null) return StepResult.NotFound("Match not found.");
        if (callerId != match.Player1Id && callerId != match.Player2Id) return StepResult.Forbidden("Only the players in this game can dispute it.");
        if (match.SubmittedAt is null) return StepResult.Conflict("No result has been submitted yet.");
        if (match.ConfirmedAt is not null) return StepResult.Conflict("This result is already confirmed and locked.");
        if (callerId == match.SubmittedBy) return StepResult.Forbidden("You can't dispute a result you submitted.");
        if (match.Status == MatchStatus.Disputed) return StepResult.Conflict("This result is already disputed.");

        var now = DateTime.UtcNow;
        match.Status = MatchStatus.Disputed;
        match.DisputedBy = callerId;
        match.DisputedAt = now;
        match.DisputeReason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim(), MaxDisputeReason);
        await ResolvePendingNotificationsAsync(match.Id, now, ct);

        var callerName = await PlayerNameAsync(callerId, ct);
        var note = string.IsNullOrWhiteSpace(reason) ? "" : $" Reason: {reason.Trim()}";
        // The league's managers and every site admin (an admin manages every league, even one they don't play in).
        var managers = await db.LeagueMembers
            .Where(m => m.LeagueId == match.LeagueId && m.Role == MemberRole.Manager)
            .Select(m => m.PlayerId)
            .Union(SiteAdmins.PlayerIds(db))
            .ToListAsync(ct);
        foreach (var managerId in managers.Append(match.SubmittedBy ?? 0).Where(id => id != 0).Distinct())
        {
            db.Notifications.Add(new Notification
            {
                RecipientPlayerId = managerId,
                LeagueId = match.LeagueId,
                PhaseId = match.PhaseId,
                MatchId = match.Id,
                Type = "MatchDisputed",
                Message = $"{callerName} disputed the result of match #{match.Id}.{note}",
                ActionRequired = managers.Contains(managerId),
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);
        return StepResult.Success;
    }

    /// <summary>Confirms every no-show reported more than 48 hours ago that nobody disputed.</summary>
    public async Task<int> AutoConfirmDueNoShowsAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - NoShowAutoConfirmAfter;
        var pending = await db.Matches
            .Where(m => m.ResultType == MatchResultType.NoShow && m.ConfirmedAt == null && m.Status == MatchStatus.Played)
            .Select(m => new { m.Id, m.SubmittedAt })
            .ToListAsync(ct);

        var confirmed = 0;
        foreach (var m in pending.Where(m => m.SubmittedAt is not null && m.SubmittedAt <= cutoff))
        {
            var result = await ConfirmAsync(m.Id, null, ct);
            if (result.Ok) confirmed++;
            else logger.LogWarning("Auto-confirm of no-show match {MatchId} skipped: {Error}", m.Id, result.Error);
        }
        return confirmed;
    }

    /// <summary>
    /// Locks a result: confirmed by <paramref name="confirmedBy"/> (null: automatically) and, for a played game, Elo
    /// applied to both players. No-shows don't change Elo. Saved by the caller.
    /// </summary>
    private async Task LockResultAsync(Match match, int? confirmedBy, DateTime now, CancellationToken ct)
    {
        match.ConfirmedAt = now;
        match.ConfirmedBy = confirmedBy;
        match.AutoConfirmed = confirmedBy is null;
        if (match.ResultType != MatchResultType.Played) return;

        var phase = await db.LeaguePhases.SingleAsync(p => p.Id == match.PhaseId, ct);
        var members = await db.LeagueMembers
            .Where(m => m.LeagueId == match.LeagueId && (m.PlayerId == match.Player1Id || m.PlayerId == match.Player2Id))
            .ToListAsync(ct);
        var p1 = members.Single(m => m.PlayerId == match.Player1Id);
        var p2 = members.Single(m => m.PlayerId == match.Player2Id);
        var elo = EloCalculator.Calculate(p1.CurrentElo, p2.CurrentElo, match.Player1VP ?? 0, match.Player2VP ?? 0, phase.EloKFactor);

        db.RatingHistory.Add(new RatingHistoryEntry
        {
            LeagueId = match.LeagueId, PhaseId = match.PhaseId, PlayerId = p1.PlayerId, MatchId = match.Id,
            RatingBefore = p1.CurrentElo, RatingAfter = elo.NewRatingA, Delta = elo.DeltaA, KFactorUsed = phase.EloKFactor, CreatedAt = now
        });
        db.RatingHistory.Add(new RatingHistoryEntry
        {
            LeagueId = match.LeagueId, PhaseId = match.PhaseId, PlayerId = p2.PlayerId, MatchId = match.Id,
            RatingBefore = p2.CurrentElo, RatingAfter = elo.NewRatingB, Delta = elo.DeltaB, KFactorUsed = phase.EloKFactor, CreatedAt = now
        });
        p1.CurrentElo = elo.NewRatingA;
        p2.CurrentElo = elo.NewRatingB;
    }

    private const string RoundNotStarted = "This game's round hasn't started yet.";

    /// <summary>Whether the game's round has begun (RoundStartNotices.StartOf); games drawn ahead wait for it.</summary>
    private async Task<bool> RoundStartedAsync(Match match, CancellationToken ct)
    {
        var dates = await db.PhaseRounds.AsNoTracking()
            .SingleOrDefaultAsync(r => r.PhaseId == match.PhaseId && r.RoundNumber == match.RoundNumber, ct);
        var roundLengthDays = await db.Leagues.Where(l => l.Id == match.LeagueId).Select(l => l.RoundLengthDays).SingleAsync(ct);
        return DateTime.UtcNow >= RoundStartNotices.StartOf(dates?.StartsOn, dates?.PlayBy, roundLengthDays, match.CreatedAt);
    }

    private static StepResult CheckCanSubmit(Match? match, int callerId)
    {
        if (match is null) return StepResult.NotFound("Match not found.");
        if (callerId != match.Player1Id && callerId != match.Player2Id) return StepResult.Forbidden("You can only enter results for your own games.");
        if (match.Status == MatchStatus.Cancelled) return StepResult.Conflict("This match was cancelled.");
        if (match.SubmittedAt is not null || match.ConfirmedAt is not null) return StepResult.Conflict("A result has already been submitted for this game.");
        return StepResult.Success;
    }

    /// <summary>
    /// Copies each player's current roster for the phase into MatchArmies (the list they used), with the Force Disposition
    /// picked for this battle where one was given, otherwise the roster's.
    /// </summary>
    private async Task SnapshotArmiesAsync(Match match, CancellationToken ct, IReadOnlyDictionary<int, ForceDisposition?>? dispositions = null)
    {
        var rosters = await db.PhaseRosters
            .Where(r => r.PhaseId == match.PhaseId && (r.PlayerId == match.Player1Id || r.PlayerId == match.Player2Id))
            .ToListAsync(ct);
        var existing = await db.MatchArmies.Where(a => a.MatchId == match.Id).Select(a => a.PlayerId).ToListAsync(ct);
        foreach (var r in rosters.Where(r => !existing.Contains(r.PlayerId)))
        {
            db.MatchArmies.Add(new MatchArmy
            {
                MatchId = match.Id, PlayerId = r.PlayerId, Faction = r.Faction, Detachment = r.Detachment,
                ListText = r.ListText, ListUrl = r.ListUrl, TotalPoints = r.TotalPoints,
                ForceDisposition = dispositions?.GetValueOrDefault(r.PlayerId) ?? r.ForceDisposition
            });
        }
    }

    private async Task ResolvePendingNotificationsAsync(int matchId, DateTime now, CancellationToken ct)
    {
        var pending = await db.Notifications
            .Where(n => n.MatchId == matchId && n.ActionRequired && n.ResolvedAt == null)
            .ToListAsync(ct);
        foreach (var n in pending) n.ResolvedAt = now;
    }

    private async Task<string> PlayerNameAsync(int playerId, CancellationToken ct) =>
        await db.Players.Where(p => p.Id == playerId).Select(p => p.DisplayName).SingleOrDefaultAsync(ct) ?? "Your opponent";
}
