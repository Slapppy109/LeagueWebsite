using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using LeagueApi.Domain;

namespace LeagueApi.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    LeagueDbContext db,
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager,
    LeagueInvites leagueInvites,
    MatchPairing pairing) : ControllerBase
{
    /// <summary>
    /// Creates an account from an invite code: Identity user + Player profile, joins the invite's league (if any),
    /// marks the invite used and signs the new user in. Everything happens in one transaction.
    /// The first-run invite (created by "system") makes the new user the site admin.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<MeResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var codeHash = InviteCodes.Hash(request.InviteCode);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var invite = await db.Invites.AsNoTracking().SingleOrDefaultAsync(i => i.CodeHash == codeHash, cancellationToken);
        if (invite is null || invite.InvitedPlayerId is not null || invite.UsedAt is not null || invite.RevokedAt is not null
            || invite.DeclinedAt is not null || invite.ExpiresAt <= now)
        {
            return InvalidInvite();
        }

        var email = request.Email.Trim();
        var user = new IdentityUser { UserName = email, Email = email };

        // Claim the invite first. The UsedAt == null condition makes this safe if two people use the same code at once.
        var claimed = await db.Invites
            .Where(i => i.Id == invite.Id && i.UsedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.UsedAt, now)
                .SetProperty(i => i.UsedByUserId, user.Id), cancellationToken);
        if (claimed == 0)
        {
            return InvalidInvite();
        }

        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            return IdentityErrors(created); // the transaction rolls back, so the invite stays unused
        }

        var isAdmin = invite.CreatedByUserId == InviteCodes.SystemCreator;
        if (isAdmin)
        {
            var roleAdded = await userManager.AddToRoleAsync(user, Roles.Admin);
            if (!roleAdded.Succeeded)
            {
                return IdentityErrors(roleAdded);
            }
        }

        var player = new Player { UserId = user.Id, DisplayName = request.DisplayName.Trim(), CreatedAt = now, LastSignInAt = now };
        db.Players.Add(player);

        if (invite.LeagueId is int leagueId)
        {
            var startingElo = await db.Leagues
                .Where(l => l.Id == leagueId)
                .Select(l => (double?)l.StartingElo)
                .SingleOrDefaultAsync(cancellationToken);
            if (startingElo is not null)
            {
                db.LeagueMembers.Add(new LeagueMember
                {
                    LeagueId = leagueId,
                    Player = player,
                    CurrentElo = startingElo.Value,
                    JoinedAt = now
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (invite.LeagueId is int joinedLeagueId)
        {
            await pairing.RedrawForNewMemberAsync(joinedLeagueId, cancellationToken);
            await leagueInvites.NotifyCreatorAsync(invite, NotificationTypes.InviteAccepted,
                $"{player.DisplayName} signed up and joined {await leagueInvites.LeagueNameAsync(joinedLeagueId, cancellationToken)} with your invite.",
                cancellationToken);
        }

        await signInManager.SignInAsync(user, isPersistent: true);
        return await BuildMeAsync(user.Id, isAdmin, cancellationToken);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<MeResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return WrongEmailOrPassword();
        }

        var result = await signInManager.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                type: "locked-out",
                detail: "Too many failed sign-in attempts. Try again in 15 minutes.");
        }
        if (!result.Succeeded)
        {
            return WrongEmailOrPassword();
        }

        // For the Admin page's "Last signed in".
        await db.Players.Where(p => p.UserId == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastSignInAt, DateTime.UtcNow), cancellationToken);

        var isAdmin = await userManager.IsInRoleAsync(user, Roles.Admin);
        return await BuildMeAsync(user.Id, isAdmin, cancellationToken);
    }

    /// <summary>
    /// Sets a new password from a reset link an admin made on the Admin page. The link works once (the token is tied
    /// to the account's security stamp, which changes here) and for one day. Returns the email so the page can offer
    /// to sign in.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<ActionResult<PasswordResetDone>> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(request.UserId);
        var deleted = user is null || await db.Players.AnyAsync(p => p.UserId == user.Id && p.DeletedAt != null, cancellationToken);
        if (user is null || deleted)
        {
            return InvalidResetLink();
        }

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.Password);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)) ? InvalidResetLink() : IdentityErrors(result);
        }

        // A fresh start: clear any lockout from wrong guesses.
        await userManager.ResetAccessFailedCountAsync(user);
        await userManager.SetLockoutEndDateAsync(user, null);
        return new PasswordResetDone(user.Email ?? "");
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return NoContent();
    }

    /// <summary>The signed-in user. 401 when not signed in.</summary>
    [HttpGet("me")]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User)!;
        return await BuildMeAsync(userId, User.IsInRole(Roles.Admin), cancellationToken);
    }

    private async Task<ActionResult<MeResponse>> BuildMeAsync(string userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var me = await (
                from p in db.Players
                join u in db.Users on p.UserId equals u.Id
                where p.UserId == userId
                select new MeResponse(
                    p.Id,
                    p.DisplayName,
                    u.Email!,
                    isAdmin,
                    p.Memberships
                        .OrderBy(m => m.League.Name)
                        .Select(m => new MyLeague(m.LeagueId, m.League.Name, m.Role))
                        .ToList()))
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (me is null)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, detail: "This account has no player profile.");
        }
        return me;
    }

    private ActionResult InvalidInvite()
    {
        ModelState.AddModelError(nameof(RegisterRequest.InviteCode), "This invite code is invalid, already used, revoked or expired.");
        return ValidationProblem(ModelState);
    }

    private ActionResult IdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            var field = error.Code.StartsWith("Password", StringComparison.Ordinal) ? nameof(RegisterRequest.Password)
                : error.Code.Contains("Email") || error.Code.Contains("UserName") ? nameof(RegisterRequest.Email)
                : string.Empty;
            ModelState.AddModelError(field, error.Description);
        }
        return ValidationProblem(ModelState);
    }

    private ActionResult InvalidResetLink() =>
        Problem(statusCode: StatusCodes.Status400BadRequest, type: "invalid-reset-link",
            detail: "This reset link has expired, was already used, or isn't valid. Ask a site admin for a new one.");

    private ActionResult WrongEmailOrPassword() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, detail: "That email and password don't match. Check them and try again.");
}
