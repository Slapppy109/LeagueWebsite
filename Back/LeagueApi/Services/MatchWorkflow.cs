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
    /// Confirms a submitted result. callerId null = confirmed automatically: a no-show after 48 hours, or a result
    /// that was waiting on a player whose account was deleted (AdminController.DeletePlayer).
    /// </summary>
    public async Task<StepResult> ConfirmAsync(int matchId, int? callerId, CancellationToken ct)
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

        match.ConfirmedAt = now;
        match.ConfirmedBy = callerId;
        match.AutoConfirmed = callerId is null;

        if (match.ResultType == MatchResultType.Played)
        {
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
