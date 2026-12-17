using System.Text;
using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// The Manage page: paint points, pairings, league point adjustments and rules for one league. Only that league's
/// managers and site admins (who manage every league) can use it; the server checks on every call.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/manage")]
public class ManageController(LeagueDbContext db, CurrentPlayer currentPlayer, MatchPairing pairing, MatchWorkflow workflow) : ControllerBase
{
    public const string PaintPointsAwardedType = "PaintPointsAwarded";
    public const string PointsAdjustedType = "PointsAdjusted";
    public const string RulesUpdatedType = "RulesUpdated";

    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // ---------------- Paint points ----------------

    /// <summary>
    /// Every player's before and after photo and paint points for a phase: the one given, else the active phase,
    /// else the last finished one.
    /// </summary>
    [HttpGet("painting")]
    public async Task<ActionResult<ManagePainting>> Painting(int leagueId, int? phaseId, CancellationToken ct)
    {
        var (_, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        if (!await db.Leagues.AnyAsync(l => l.Id == leagueId && l.UsesPhases, ct)) return NoPainting();

        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId).OrderBy(p => p.PhaseNumber).ToListAsync(ct);
        var phase = phaseId is int id
            ? phases.FirstOrDefault(p => p.Id == id)
            : phases.FirstOrDefault(p => p.Status == PhaseStatus.Active) ?? phases.LastOrDefault(p => p.Status == PhaseStatus.Finished) ?? phases.FirstOrDefault();
        if (phase is null) return NotFound();

        var ends = await LeagueSchedule.PhaseEndsAsync(db, leagueId, ct);
        var members = await db.LeagueMembers.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && m.Player.DeletedAt == null)
            .Select(m => new { m.PlayerId, m.Player.DisplayName })
            .ToListAsync(ct);
        var submissions = await db.PaintSubmissions.AsNoTracking().Where(s => s.PhaseId == phase.Id).ToDictionaryAsync(s => s.PlayerId, ct);
        var awards = await db.PhasePaintPoints.AsNoTracking().Where(p => p.PhaseId == phase.Id).ToDictionaryAsync(p => p.PlayerId, ct);

        var rows = members
            .Select(m => Row(m.PlayerId, m.DisplayName, submissions.GetValueOrDefault(m.PlayerId), awards.GetValueOrDefault(m.PlayerId)))
            .OrderBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ManagePainting(
            new ManagePhase(phase.Id, phase.PhaseNumber, phase.Name, phase.PointsLimit, phase.MaxPaintPoints, phase.Status,
                ends.TryGetValue(phase.Id, out var end) ? end : null),
            rows);
    }

    /// <summary>
    /// Scores a player's painting for a phase, or changes the score. Needs both photos; scoring closes the player's
    /// uploads for the phase. The player is told in the bell.
    /// </summary>
    [HttpPut("painting/{playerId:int}")]
    public async Task<ActionResult<ManagePaintRow>> AwardPaintPoints(int leagueId, int playerId, AwardPaintPointsRequest request, CancellationToken ct)
    {
        var (me, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;

        var phase = await db.LeaguePhases.Include(p => p.League).SingleOrDefaultAsync(p => p.Id == request.PhaseId && p.LeagueId == leagueId, ct);
        if (phase is null) return NotFound();
        if (!phase.League.UsesPhases || phase.MaxPaintPoints == 0) return NoPainting();
        if (phase.Status == PhaseStatus.Upcoming) return Problem(detail: "This phase hasn't started yet.", statusCode: StatusCodes.Status409Conflict);
        if (request.Points < 0 || request.Points > phase.MaxPaintPoints)
            return Problem(detail: $"Paint points for this phase go from 0 to {phase.MaxPaintPoints}.", statusCode: StatusCodes.Status400BadRequest);

        var name = await PlayerNameAsync(leagueId, playerId, ct);
        if (name is null) return Problem(detail: "That player isn't in this league.", statusCode: StatusCodes.Status404NotFound);
        var submission = await db.PaintSubmissions.AsNoTracking().SingleOrDefaultAsync(s => s.PhaseId == phase.Id && s.PlayerId == playerId, ct);
        if (submission?.BeforePhotoId is null || submission.AfterPhotoId is null)
            return Problem(detail: "Both the before and the after photo are needed first.", statusCode: StatusCodes.Status409Conflict);

        var now = DateTime.UtcNow;
        var award = await db.PhasePaintPoints.SingleOrDefaultAsync(p => p.PhaseId == phase.Id && p.PlayerId == playerId, ct);
        var before = award?.PointsAwarded;
        if (award is null)
        {
            award = new PhasePaintPoint { PhaseId = phase.Id, PlayerId = playerId };
            db.PhasePaintPoints.Add(award);
        }
        award.PointsAwarded = request.Points;
        award.ConfirmedBy = me;
        award.ConfirmedAt = now;

        if (before != request.Points)
        {
            Notify(playerId, leagueId, PaintPointsAwardedType, now, phase.Id, before is null
                ? $"You were awarded {Plural(request.Points, "paint point", "paint points")} for {phase.Name}. Your photo uploads for it are now closed."
                : $"Your paint points for {phase.Name} are now {request.Points} (were {before}).");
        }
        await db.SaveChangesAsync(ct);
        return Row(playerId, name, submission, award);
    }

    // ---------------- League points ----------------

    /// <summary>Every league point adjustment in the league, newest first.</summary>
    [HttpGet("adjustments")]
    public async Task<ActionResult<List<ManageAdjustment>>> Adjustments(int leagueId, CancellationToken ct)
    {
        var (_, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        return await (
                from a in db.PointAdjustments.AsNoTracking()
                where a.LeagueId == leagueId
                join issuer in db.Players on a.IssuedBy equals issuer.Id
                orderby a.CreatedAt descending, a.Id descending
                select new ManageAdjustment(a.Id, a.CreatedAt, a.PlayerId, a.Player.DisplayName, a.Points, a.Reason, issuer.DisplayName, a.RevokedAt != null))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Deducts (negative Points) or awards league points, with a public reason. It counts in the active phase (else
    /// the last one that has started) and doesn't change Elo. The player is told in the bell.
    /// </summary>
    [HttpPost("adjustments")]
    public async Task<ActionResult<ManageAdjustment>> Adjust(int leagueId, AdjustPointsRequest request, CancellationToken ct)
    {
        var (me, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        var reason = request.Reason?.Trim() ?? "";
        if (request.Points == 0 || Math.Abs(request.Points) > AdjustPointsRequest.MaxPoints)
            return Problem(detail: $"Choose from 1 to {AdjustPointsRequest.MaxPoints} league points.", statusCode: StatusCodes.Status400BadRequest);
        if (reason.Length == 0) return Problem(detail: "Give a reason, so players can see why.", statusCode: StatusCodes.Status400BadRequest);
        if (reason.Length > AdjustPointsRequest.MaxReason)
            return Problem(detail: $"Keep the reason to {AdjustPointsRequest.MaxReason} characters.", statusCode: StatusCodes.Status400BadRequest);

        var name = await PlayerNameAsync(leagueId, request.PlayerId, ct);
        if (name is null) return Problem(detail: "That player isn't in this league.", statusCode: StatusCodes.Status404NotFound);
        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId).OrderBy(p => p.PhaseNumber).ToListAsync(ct);
        var phase = phases.FirstOrDefault(p => p.Status == PhaseStatus.Active) ?? phases.LastOrDefault(p => p.Status != PhaseStatus.Upcoming);
        if (phase is null) return Problem(detail: "The league hasn't started yet.", statusCode: StatusCodes.Status409Conflict);

        var now = DateTime.UtcNow;
        var adjustment = new PointAdjustment
        {
            LeagueId = leagueId, PhaseId = phase.Id, PlayerId = request.PlayerId, Points = request.Points, Reason = reason,
            IssuedBy = me, CreatedAt = now,
        };
        db.PointAdjustments.Add(adjustment);
        var amount = Plural(Math.Abs(request.Points), "league point", "league points");
        Notify(request.PlayerId, leagueId, PointsAdjustedType, now, phase.Id,
            request.Points < 0 ? $"{amount} deducted: {reason}" : $"{amount} awarded: {reason}");
        await db.SaveChangesAsync(ct);

        var issuer = await db.Players.AsNoTracking().Where(p => p.Id == me).Select(p => p.DisplayName).SingleAsync(ct);
        return new ManageAdjustment(adjustment.Id, now, request.PlayerId, name, request.Points, reason, issuer, false);
    }

    // ---------------- Pairings ----------------

    /// <summary>
    /// The league's pairing plan (round robin, then Swiss), the round-robin rounds drawn ahead and, when Swiss is
    /// next, the games it waits for. Pairing itself happens by itself (MatchPairing.SyncAsync, every minute).
    /// </summary>
    [HttpGet("pairings")]
    public async Task<ActionResult<PairingPlan>> Pairings(int leagueId, CancellationToken ct)
    {
        var (_, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        return await PlanAsync(leagueId, ct);
    }

    /// <summary>Moves where Swiss starts (null: back to the league setting) and draws the plan again.</summary>
    [HttpPut("pairings/plan")]
    public async Task<ActionResult<PairingPlan>> SetPlan(int leagueId, PairingPlanRequest request, CancellationToken ct)
    {
        var (_, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        var result = await pairing.SetPlanAsync(leagueId, request.SwissStartRound, ct);
        if (!result.Ok) return Failed(result);
        return await PlanAsync(leagueId, ct);
    }

    /// <summary>
    /// Records that a player didn't turn up for a game nobody has entered: the other player wins by the league's
    /// no-show score, confirmed at once. If that completes the round, the next Swiss round is paired straight away.
    /// </summary>
    [HttpPost("matches/{matchId:int}/no-show")]
    public async Task<ActionResult<PairingPlan>> RecordNoShow(int leagueId, int matchId, RecordNoShowRequest request, CancellationToken ct)
    {
        var (me, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        if (request.AbsentPlayerId is not int absent) return Problem(detail: "Choose the player who didn't turn up.", statusCode: StatusCodes.Status400BadRequest);
        if (!await db.Matches.AnyAsync(m => m.Id == matchId && m.LeagueId == leagueId, ct))
            return Problem(detail: "Match not found.", statusCode: StatusCodes.Status404NotFound);
        var result = await workflow.RecordNoShowAsync(matchId, absent, me, ct);
        if (!result.Ok) return Failed(result);
        await pairing.SyncLeagueAsync(leagueId, ct);
        return await PlanAsync(leagueId, ct);
    }

    private async Task<ActionResult<PairingPlan>> PlanAsync(int leagueId, CancellationToken ct)
    {
        var view = await pairing.ViewAsync(leagueId, ct);
        if (view is null) return Problem(detail: "League not found.", statusCode: StatusCodes.Status404NotFound);
        return new PairingPlan(
            view.League.UsesPhases, view.League.SwissFromPoints, view.SwissStart, view.DefaultSwissStart, view.League.SwissStartRound is not null,
            view.Rounds.Select(Slot).ToList(), view.NextRound?.LeagueRound, view.CanChangePlan,
            view.FutureRoundRobin.Select(Round).ToList(), view.NextSwiss?.LeagueRound, view.WaitingOn?.LeagueRound, view.WaitingOnGames,
            view.OpenGames.Select(g => new PairingOpenGame(g.Id, g.Player1Id, g.Player2Id,
                g.Status == MatchStatus.Disputed ? "Disputed" : g.SubmittedAt is not null ? "Entered" : "NotPlayed")).ToList(),
            await PairingPlayersAsync(leagueId, ct));
    }

    /// <summary>Each current player's standing (rank and league points), wins (as on the Player page) and Elo.</summary>
    private async Task<List<PairingPlayer>> PairingPlayersAsync(int leagueId, CancellationToken ct)
    {
        var standings = await db.LeagueStandings.AsNoTracking().Where(s => s.LeagueId == leagueId).ToDictionaryAsync(s => s.PlayerId, ct);
        var wins = (await db.PlayerRecords.AsNoTracking().Where(r => r.LeagueId == leagueId)
                .Select(r => new { r.PlayerId, Won = r.Wins + r.WinsByDefault }).ToListAsync(ct))
            .GroupBy(r => r.PlayerId).ToDictionary(g => g.Key, g => g.Sum(r => r.Won));
        var members = await db.LeagueMembers.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && m.Player.DeletedAt == null)
            .Select(m => new { m.PlayerId, m.Player.DisplayName, m.CurrentElo })
            .ToListAsync(ct);
        return members
            .Select(m =>
            {
                var s = standings.GetValueOrDefault(m.PlayerId);
                return new PairingPlayer(m.PlayerId, m.DisplayName, s?.Position ?? 0, s?.TotalPoints ?? 0, wins.GetValueOrDefault(m.PlayerId), m.CurrentElo);
            })
            .OrderBy(p => p.Rank).ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static PairingSlot Slot(MatchPairing.Slot s) => new(s.LeagueRound, s.PhaseId, s.PhaseNumber, s.RoundNumber, s.PointsLimit, s.StartsOn, s.PlayBy);

    private static PairingRound Round(MatchPairing.PlannedRound r) =>
        new(Slot(r.Slot), r.Games.Select(g => new PairingGame(g.Player1Id, g.Player2Id)).ToList(), r.ByePlayerId);

    // ---------------- Disputes ----------------

    /// <summary>Every disputed result in the league that a manager hasn't settled, oldest first.</summary>
    [HttpGet("disputes")]
    public async Task<ActionResult<List<ManageDispute>>> Disputes(int leagueId, CancellationToken ct)
    {
        var (_, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        return await DisputesAsync(leagueId, ct);
    }

    /// <summary>
    /// Settles a disputed result: keep it, change the score, record a no-show or void the game. Both players are told.
    /// If the next Swiss round was waiting for this game, it's paired straight away. Returns the disputes still open.
    /// </summary>
    [HttpPost("disputes/{matchId:int}")]
    public async Task<ActionResult<List<ManageDispute>>> SettleDispute(int leagueId, int matchId, SettleDisputeRequest request, CancellationToken ct)
    {
        var (me, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        if (!Enum.TryParse<MatchWorkflow.Remedy>(request.Remedy, ignoreCase: true, out var remedy) || !Enum.IsDefined(remedy))
            return Problem(detail: "Choose how to settle it: Keep, Change, NoShow or Void.", statusCode: StatusCodes.Status400BadRequest);
        if (!await db.Matches.AnyAsync(m => m.Id == matchId && m.LeagueId == leagueId, ct))
            return Problem(detail: "Match not found.", statusCode: StatusCodes.Status404NotFound);
        var result = await workflow.SettleDisputeAsync(matchId, me, remedy, request.Player1VP, request.Player2VP, request.AbsentPlayerId, request.Message, ct);
        if (!result.Ok) return Failed(result);
        await pairing.SyncLeagueAsync(leagueId, ct);
        return await DisputesAsync(leagueId, ct);
    }

    private async Task<List<ManageDispute>> DisputesAsync(int leagueId, CancellationToken ct)
    {
        var matches = await db.Matches.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && m.Status == MatchStatus.Disputed && m.ConfirmedAt == null)
            .OrderBy(m => m.DisputedAt ?? m.SubmittedAt).ThenBy(m => m.Id)
            .ToListAsync(ct);
        if (matches.Count == 0) return [];

        var ids = matches.Select(m => m.Id).ToList();
        var playerIds = matches.SelectMany(m => new[] { m.Player1Id, m.Player2Id }).Distinct().ToList();
        var names = await db.Players.AsNoTracking().Where(p => playerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct);
        // Disputes made before migration 011 kept their date and reason only in the managers' bell message.
        var notices = (await db.Notifications.AsNoTracking()
                .Where(n => n.MatchId != null && ids.Contains(n.MatchId.Value) && n.Type == "MatchDisputed")
                .Select(n => new { MatchId = n.MatchId!.Value, n.CreatedAt, n.Message })
                .ToListAsync(ct))
            .GroupBy(n => n.MatchId).ToDictionary(g => g.Key, g => g.MaxBy(n => n.CreatedAt)!);
        var view = await pairing.ViewAsync(leagueId, ct);
        var slots = view?.Rounds.ToDictionary(r => (r.PhaseId, r.RoundNumber)) ?? [];
        var waitingOn = view?.NextSwiss is null ? null : view.WaitingOn;

        return matches.Select(m =>
        {
            var slot = slots.GetValueOrDefault((m.PhaseId, m.RoundNumber));
            var disputer = m.DisputedBy ?? (m.SubmittedBy == m.Player1Id ? m.Player2Id : m.SubmittedBy == m.Player2Id ? m.Player1Id : (int?)null);
            var notice = notices.GetValueOrDefault(m.Id);
            var reason = m.DisputeReason ?? (notice?.Message.Split(" Reason: ", 2) is [_, var r] ? r : null);
            string? Name(int? id) => id is int i ? names.GetValueOrDefault(i) ?? "Deleted player" : null;
            return new ManageDispute(m.Id, slot is null ? null : Slot(slot), m.Player1Id, Name(m.Player1Id)!, m.Player2Id, Name(m.Player2Id)!,
                m.ResultType.ToString(), m.Player1VP, m.Player2VP, m.WinnerId, m.NoShowPlayerId,
                m.SubmittedBy, Name(m.SubmittedBy), m.SubmittedAt, disputer, Name(disputer), m.DisputedAt ?? notice?.CreatedAt,
                reason, m.MissionName, m.BattleReportUrl,
                waitingOn is not null && slot is not null && slot.LeagueRound == waitingOn.LeagueRound);
        }).ToList();
    }

    // ---------------- Rules ----------------

    /// <summary>
    /// Publishes an imported Markdown file as the league's next rules version. Players read it with
    /// GET /api/leagues/{leagueId}/rules; with Notify they're told in the bell.
    /// </summary>
    [HttpPost("rules")]
    public async Task<ActionResult<RulesVersion>> PublishRules(int leagueId, PublishRulesRequest request, CancellationToken ct)
    {
        var (me, denied) = await ManagerAsync(leagueId, ct);
        if (denied is not null) return denied;
        // Just the name, whichever separator the browser used (some send C:\fakepath\rules.md).
        var fileName = (request.FileName ?? "").Trim().Split('/', '\\').Last();
        var markdown = request.Markdown ?? "";
        if (fileName.Length is 0 or > 100
            || !(fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)))
            return Problem(detail: "That isn't a Markdown file. Choose a .md file.", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrWhiteSpace(markdown)) return Problem(detail: "That file is empty.", statusCode: StatusCodes.Status400BadRequest);
        if (Encoding.UTF8.GetByteCount(markdown) > PublishRulesRequest.MaxBytes)
            return Problem(detail: "That file is over 200 KB.", statusCode: StatusCodes.Status413PayloadTooLarge);

        var now = DateTime.UtcNow;
        var version = (await db.RuleVersions.Where(r => r.LeagueId == leagueId).MaxAsync(r => (int?)r.Version, ct) ?? 0) + 1;
        db.RuleVersions.Add(new RuleVersion
        {
            LeagueId = leagueId, Version = version, FileName = fileName, Markdown = markdown, PublishedBy = me, PublishedAt = now,
        });
        if (request.Notify)
        {
            var leagueName = await db.Leagues.Where(l => l.Id == leagueId).Select(l => l.Name).SingleAsync(ct);
            var players = await db.LeagueMembers
                .Where(m => m.LeagueId == leagueId && m.PlayerId != me && m.Player.DeletedAt == null)
                .Select(m => m.PlayerId).ToListAsync(ct);
            foreach (var player in players)
            {
                Notify(player, leagueId, RulesUpdatedType, now, null, $"The rules for {leagueName} have changed (version {version}).");
            }
        }
        // Two publishes at the same moment: the second fails on UQ_RuleVersions_League_Version rather than reusing the number.
        await db.SaveChangesAsync(ct);
        var by = await db.Players.AsNoTracking().Where(p => p.Id == me).Select(p => p.DisplayName).SingleAsync(ct);
        return new RulesVersion(version, fileName, markdown, now, by);
    }

    // ---------------- Helpers ----------------

    /// <summary>The signed-in player's id if they may manage the league; otherwise the response to send instead.</summary>
    private async Task<(int Me, ActionResult? Denied)> ManagerAsync(int leagueId, CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return (0, Forbid());
        if (!await db.Leagues.AnyAsync(l => l.Id == leagueId, ct)) return (0, NotFound());
        var manages = IsAdmin || await db.LeagueMembers.AnyAsync(m => m.LeagueId == leagueId && m.PlayerId == me && m.Role == MemberRole.Manager, ct);
        return manages ? (me.Value, null) : (0, Problem(detail: "Only this league's managers can do that.", statusCode: StatusCodes.Status403Forbidden));
    }

    private Task<string?> PlayerNameAsync(int leagueId, int playerId, CancellationToken ct) =>
        db.LeagueMembers.Where(m => m.LeagueId == leagueId && m.PlayerId == playerId && m.Player.DeletedAt == null)
            .Select(m => m.Player.DisplayName).SingleOrDefaultAsync(ct);

    private void Notify(int playerId, int leagueId, string type, DateTime now, int? phaseId, string message) =>
        db.Notifications.Add(new Notification
        {
            RecipientPlayerId = playerId, LeagueId = leagueId, PhaseId = phaseId, Type = type, Message = message, CreatedAt = now,
        });

    private static ManagePaintRow Row(int playerId, string name, PaintSubmission? s, PhasePaintPoint? award) =>
        new(playerId, name, s?.BeforePhotoId, s?.AfterPhotoId, award?.PointsAwarded, award?.ConfirmedAt);

    private ObjectResult NoPainting() => Problem(detail: "This league has no painting.", statusCode: StatusCodes.Status409Conflict);

    private ObjectResult Failed(StepResult result) => Problem(detail: result.Error, statusCode: result.StatusCode);

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
