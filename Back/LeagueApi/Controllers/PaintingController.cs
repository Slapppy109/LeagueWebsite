using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.PlayerPage;
using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>The signed-in player uploads their own before/after painting photos for the active phase.</summary>
[ApiController]
[Route("api/leagues/{leagueId:int}/phases/{phaseId:int}/painting")]
public class PaintingController(LeagueDbContext db, CurrentPlayer currentPlayer, PhotoStorage storage, BeforePhotoRequests beforePhotoRequests)
    : ControllerBase
{
    private const long MaxRequest = PhotoStorage.MaxBytes + 64 * 1024;

    /// <summary>multipart/form-data with one file field named "photo". Replaces an earlier before photo.</summary>
    [HttpPost("before")]
    [RequestSizeLimit(MaxRequest)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequest)]
    public Task<IActionResult> UploadBefore(int leagueId, int phaseId, IFormFile? photo, CancellationToken ct) =>
        Upload(leagueId, phaseId, "before", photo, ct);

    /// <summary>multipart/form-data with one file field named "photo". Needs a before photo first. Replaces an earlier after photo.</summary>
    [HttpPost("after")]
    [RequestSizeLimit(MaxRequest)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequest)]
    public Task<IActionResult> UploadAfter(int leagueId, int phaseId, IFormFile? photo, CancellationToken ct) =>
        Upload(leagueId, phaseId, "after", photo, ct);

    private async Task<IActionResult> Upload(int leagueId, int phaseId, string slot, IFormFile? photo, CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        if (me is null) return Forbid();
        if (!await db.LeagueMembers.AnyAsync(m => m.LeagueId == leagueId && m.PlayerId == me, ct))
            return Problem(detail: "You're not in this league.", statusCode: StatusCodes.Status403Forbidden);

        var phase = await db.LeaguePhases.Include(p => p.League).SingleOrDefaultAsync(p => p.Id == phaseId && p.LeagueId == leagueId, ct);
        if (phase is null) return NotFound();
        if (!phase.League.UsesPhases) return Problem(detail: "This league has no painting.", statusCode: 409);
        if (phase.Status != PhaseStatus.Active) return Problem(detail: "Photos can only be uploaded for the active phase.", statusCode: 409);
        // Closes on the deadline itself, not when LeagueSchedule next runs and marks the phase Finished.
        if ((await LeagueSchedule.PhaseEndsAsync(db, leagueId, ct)).TryGetValue(phaseId, out var end) && DateTime.UtcNow > end)
            return Problem(detail: "This phase has ended, so photos can't be uploaded any more.", statusCode: 409);
        if (await db.PhasePaintPoints.AnyAsync(p => p.PhaseId == phaseId && p.PlayerId == me, ct))
            return Problem(detail: "Paint points for this phase have already been awarded.", statusCode: 409);

        if (photo is null || photo.Length == 0) return Problem(detail: "Choose a photo to upload.", statusCode: 400);
        if (photo.Length > PhotoStorage.MaxBytes) return Problem(detail: "Photos can be at most 10 MB.", statusCode: 413);

        await using var buffer = new MemoryStream();
        await photo.CopyToAsync(buffer, ct);
        if (PhotoStorage.DetectContentType(buffer.GetBuffer().AsSpan(0, (int)Math.Min(12, buffer.Length))) is null)
            return Problem(detail: "Only JPEG, PNG and WebP photos are accepted.", statusCode: 415);

        var submission = await db.PaintSubmissions.SingleOrDefaultAsync(s => s.PhaseId == phaseId && s.PlayerId == me, ct);
        if (submission is null)
        {
            submission = new PaintSubmission { PhaseId = phaseId, PlayerId = me.Value };
            db.PaintSubmissions.Add(submission);
        }

        // The before photo always comes first (the database checks this too).
        if (slot == "after" && submission.BeforePhotoId is null)
            return Problem(detail: "Upload your before photo first. The after photo can be added once it's in.", statusCode: 409);

        var now = DateTime.UtcNow;
        var newPhoto = new Photo { Id = Guid.NewGuid(), UploadedByPlayerId = me.Value, SizeBytes = buffer.Length, CreatedAt = now };
        buffer.Position = 0;
        await storage.SaveAsync(newPhoto.Id, buffer, ct);
        db.Photos.Add(newPhoto);

        Guid? replaced;
        if (slot == "before")
        {
            replaced = submission.BeforePhotoId;
            submission.BeforePhotoId = newPhoto.Id;
            submission.BeforeAt = now;
        }
        else
        {
            replaced = submission.AfterPhotoId;
            submission.AfterPhotoId = newPhoto.Id;
            submission.AfterAt = now;
        }

        await db.SaveChangesAsync(ct);

        if (replaced is Guid old)
        {
            var oldRow = await db.Photos.SingleOrDefaultAsync(p => p.Id == old, ct);
            if (oldRow is not null) { db.Photos.Remove(oldRow); await db.SaveChangesAsync(ct); }
            storage.Delete(old);
        }

        // The "upload your before photo" request in the bell is done now.
        if (slot == "before") await beforePhotoRequests.ResolveAsync(me.Value, phaseId, ct);

        return Ok(new Contracts.PaintPhoto(newPhoto.Id, PlayerPageBuilder.PhotoUrl(newPhoto.Id), now));
    }
}
