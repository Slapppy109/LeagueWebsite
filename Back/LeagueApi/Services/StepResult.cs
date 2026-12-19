using Microsoft.AspNetCore.Mvc;

namespace LeagueApi.Services;

/// <summary>Outcome of a workflow step: success, or an HTTP status plus a message for the user.</summary>
public sealed record StepResult(int StatusCode, string? Error)
{
    public bool Ok => Error is null;
    public static StepResult Success { get; } = new(StatusCodes.Status200OK, null);
    public static StepResult NotFound(string message) => new(StatusCodes.Status404NotFound, message);
    public static StepResult Forbidden(string message) => new(StatusCodes.Status403Forbidden, message);
    public static StepResult Conflict(string message) => new(StatusCodes.Status409Conflict, message);
    public static StepResult Invalid(string message) => new(StatusCodes.Status400BadRequest, message);

    /// <summary>The error response for a failed step (ProblemDetails with the message as detail).</summary>
    public ObjectResult ToProblem(ControllerBase controller) => controller.Problem(detail: Error, statusCode: StatusCode);
}
