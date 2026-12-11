using LeagueApi.Contracts;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace LeagueApi.Controllers;

/// <summary>
/// Entering and confirming results. Only the two players in a game can act on it:
/// either one submits, the other confirms or disputes.
/// </summary>
[ApiController]
[Route("api/matches/{matchId:int}")]
public class MatchesController(MatchWorkflow workflow, CurrentPlayer currentPlayer) : ControllerBase
{
    [HttpPost("result")]
    public Task<IActionResult> SubmitResult(int matchId, SubmitResultRequest request, CancellationToken ct) =>
        Run(ct, me => workflow.SubmitResultAsync(matchId, me, request.MyVp, request.OpponentVp, request.BattleReportUrl, ct,
            request.MyDisposition, request.OpponentDisposition));

    /// <summary>Reports that the opponent didn't show up. Confirms itself after 48 hours unless disputed.</summary>
    [HttpPost("no-show")]
    public Task<IActionResult> NoShow(int matchId, CancellationToken ct) =>
        Run(ct, me => workflow.ReportNoShowAsync(matchId, me, ct));

    [HttpPost("confirm")]
    public Task<IActionResult> Confirm(int matchId, CancellationToken ct) =>
        Run(ct, me => workflow.ConfirmAsync(matchId, me, ct));

    [HttpPost("dispute")]
    public Task<IActionResult> Dispute(int matchId, DisputeRequest? request, CancellationToken ct) =>
        Run(ct, me => workflow.DisputeAsync(matchId, me, request?.Reason, ct));

    private async Task<IActionResult> Run(CancellationToken ct, Func<int, Task<StepResult>> step)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return Forbid();
        var result = await step(me.Value);
        return result.Ok ? NoContent() : Problem(detail: result.Error, statusCode: result.StatusCode);
    }
}
