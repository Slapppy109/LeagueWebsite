using LeagueApi.Auth;
using LeagueApi.Contracts;
using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;
using LeagueApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LeagueApi.Controllers;

/// <summary>
/// The Admin page: create and delete leagues, and manage accounts (site admin, league roles, password reset links,
/// delete). Site admins only. Site invites with no league are made with POST /api/invites (leagueId null).
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public class AdminController(
    LeagueDbContext db,
    UserManager<IdentityUser> userManager,
    CurrentPlayer currentPlayer,
    PhotoStorage photos,
    MatchWorkflow workflow,
    IOptions<DataProtectionTokenProviderOptions> tokenOptions) : ControllerBase
{
    public const string DeletedName = "Deleted player";

    // ---------------- Leagues ----------------

    /// <summary>Every league: running and upcoming first (latest start first), then finished (latest end first).</summary>
    [HttpGet("leagues")]
    public async Task<ActionResult<List<AdminLeague>>> Leagues(CancellationToken ct)
    {
        var rows = await LeagueRows().ToListAsync(ct);
        return rows
            .OrderBy(l => l.Status == LeagueStatus.Finished)
            .ThenByDescending(l => l.Status == LeagueStatus.Finished ? l.EndDate : l.StartDate)
            .ThenBy(l => l.Name)
            .ToList();
    }

    /// <summary>
    /// Creates a league as Starting soon (Draft) with its phases (Upcoming) and every round's dates. Rounds follow on
    /// from the start date, RoundLengthDays each; a round must be played by 11:59 PM on its last day in the admin's
    /// time zone (stored as UTC). The league's end date is the last round's last day. Optionally adds a player as its
    /// manager (they join it). Players join through invites.
    /// </summary>
    [HttpPost("leagues")]
    public async Task<ActionResult<AdminLeague>> CreateLeague(CreateLeagueRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Leagues.AnyAsync(l => l.Name.ToLower() == name.ToLower(), ct))
        {
            ModelState.AddModelError(nameof(CreateLeagueRequest.Name), "A league with that name already exists.");
        }
        var gameSystem = request.GameSystem.Trim();
        if (!CreateLeagueRequest.GameSystems.Contains(gameSystem))
        {
            ModelState.AddModelError(nameof(CreateLeagueRequest.GameSystem), "Leagues are for Warhammer 40,000 only.");
        }
        if (!request.UsesPhases && request.Phases.Count != 1)
        {
            ModelState.AddModelError(nameof(CreateLeagueRequest.Phases), "A league without phases has one set of scoring.");
        }
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZone, out var timeZone))
        {
            ModelState.AddModelError(nameof(CreateLeagueRequest.TimeZone), "That time zone isn't known.");
        }
        Player? manager = null;
        if (request.ManagerPlayerId is int managerId)
        {
            manager = await db.Players.SingleOrDefaultAsync(p => p.Id == managerId && p.DeletedAt == null, ct);
            if (manager is null)
            {
                ModelState.AddModelError(nameof(CreateLeagueRequest.ManagerPlayerId), "That player doesn't exist.");
            }
        }
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var me = await currentPlayer.GetIdAsync(User, ct);
        var start = request.StartDate!.Value;
        var league = new League
        {
            Name = name,
            GameSystem = gameSystem,
            Status = LeagueStatus.Draft,
            StartDate = start,
            StartingElo = Math.Round(request.StartingElo, 2),
            UsesPhases = request.UsesPhases,
            RoundLengthDays = request.RoundLengthDays,
            SwissFromPoints = request.SwissFromPoints,
            CreatedBy = me,
            CreatedAt = DateTime.UtcNow
        };

        // Each phase's rounds follow on from the last one's; a round runs RoundLengthDays calendar days.
        var roundStart = start;
        for (var i = 0; i < request.Phases.Count; i++)
        {
            var p = request.Phases[i];
            var phase = new LeaguePhase
            {
                PhaseNumber = i + 1,
                Name = request.UsesPhases ? $"Phase {i + 1}" : "Season",
                PointsLimit = p.PointsLimit,
                WinPoints = p.WinPoints,
                DrawPoints = p.DrawPoints,
                LossPoints = p.LossPoints,
                MaxPaintPoints = request.UsesPhases ? p.MaxPaintPoints : 0,   // no painting without phases
                EloKFactor = p.EloKFactor,
                StartDate = roundStart,
                Status = PhaseStatus.Upcoming
            };
            for (var r = 1; r <= p.Rounds; r++)
            {
                var lastDay = roundStart.AddDays(request.RoundLengthDays - 1);
                db.PhaseRounds.Add(new PhaseRound
                {
                    Phase = phase,
                    RoundNumber = r,
                    StartsOn = roundStart,
                    PlayBy = EndOfDayUtc(lastDay, timeZone!),
                    CreatedAt = DateTime.UtcNow
                });
                roundStart = roundStart.AddDays(request.RoundLengthDays);
            }
            phase.EndDate = roundStart.AddDays(-1);
            league.Phases.Add(phase);
        }
        league.EndDate = roundStart.AddDays(-1);

        if (manager is not null)
        {
            league.Members.Add(new LeagueMember
            {
                PlayerId = manager.Id, Role = MemberRole.Manager, CurrentElo = league.StartingElo, JoinedAt = DateTime.UtcNow
            });
        }
        db.Leagues.Add(league);
        await db.SaveChangesAsync(ct);

        return await LeagueRows(league.Id).SingleAsync(ct);
    }

    /// <summary>11:59 PM on a calendar day in a time zone, as UTC. Clock changes happen at night, never at 11:59 PM,
    /// but a skipped minute moves the deadline forward an hour rather than failing.</summary>
    private static DateTime EndOfDayUtc(DateOnly day, TimeZoneInfo timeZone)
    {
        var local = day.ToDateTime(new TimeOnly(23, 59));   // Kind: Unspecified, as ConvertTimeToUtc needs
        if (timeZone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, timeZone);
    }

    /// <summary>
    /// Deletes a league and everything in it: phases, rounds, rules, matches (armies, ratings, photos), point
    /// adjustments, rosters, paint submissions and points, invites, notifications and memberships. Players keep their
    /// accounts and other leagues. One transaction; photo files are removed after it commits.
    /// </summary>
    [HttpDelete("leagues/{id:int}")]
    public async Task<IActionResult> DeleteLeague(int id, CancellationToken ct)
    {
        if (!await db.Leagues.AnyAsync(l => l.Id == id, ct))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "League not found.");
        }

        const string matches = "(SELECT Id FROM Matches WHERE LeagueId = {0})";
        const string phases = "(SELECT Id FROM LeaguePhases WHERE LeagueId = {0})";
        var photoIds = await db.Database.SqlQueryRaw<string>(
                $"SELECT Id AS Value FROM Photos WHERE MatchId IN {matches} " +
                $"UNION SELECT BeforePhotoId FROM PaintSubmissions WHERE PhaseId IN {phases} AND BeforePhotoId IS NOT NULL " +
                $"UNION SELECT AfterPhotoId FROM PaintSubmissions WHERE PhaseId IN {phases} AND AfterPhotoId IS NOT NULL", id)
            .ToListAsync(ct);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            string[] steps =
            [
                $"DELETE FROM Notifications WHERE LeagueId = {{0}} OR MatchId IN {matches} OR PhaseId IN {phases} " +
                "OR InviteId IN (SELECT Id FROM Invites WHERE LeagueId = {0})",
                $"DELETE FROM PaintSubmissions WHERE PhaseId IN {phases}",
                $"DELETE FROM PhasePaintPoints WHERE PhaseId IN {phases}",
                $"DELETE FROM PhaseRosters WHERE PhaseId IN {phases}",
                "DELETE FROM RatingHistory WHERE LeagueId = {0}",
                "DELETE FROM PointAdjustments WHERE LeagueId = {0}",
                $"DELETE FROM MatchArmies WHERE MatchId IN {matches}",
                $"DELETE FROM Photos WHERE MatchId IN {matches}",
                "DELETE FROM Matches WHERE LeagueId = {0}",
                $"DELETE FROM PhaseRounds WHERE PhaseId IN {phases}",
                "DELETE FROM LeaguePhases WHERE LeagueId = {0}",
                "DELETE FROM LeagueRules WHERE LeagueId = {0}",
                "DELETE FROM RuleVersions WHERE LeagueId = {0}",
                "UPDATE Invites SET ReplacedByInviteId = NULL WHERE ReplacedByInviteId IN (SELECT Id FROM Invites WHERE LeagueId = {0})",
                "DELETE FROM Invites WHERE LeagueId = {0}",
                "DELETE FROM LeagueMembers WHERE LeagueId = {0}",
                "DELETE FROM Leagues WHERE Id = {0}",
            ];
            foreach (var sql in steps)
            {
                await db.Database.ExecuteSqlRawAsync(sql, [id], ct);
            }
            await DeletePhotoRowsAsync(photoIds, ct);
            await tx.CommitAsync(ct);
        }
        DeletePhotoFiles(photoIds);
        return NoContent();
    }

    // ---------------- Players ----------------

    /// <summary>Every account that hasn't been deleted, by name.</summary>
    [HttpGet("players")]
    public async Task<ActionResult<List<AdminPlayer>>> Players(CancellationToken ct)
    {
        var me = await currentPlayer.GetIdAsync(User, ct);
        var adminIds = (await SiteAdmins.PlayerIds(db).ToListAsync(ct)).ToHashSet();
        var rows = await (
                from p in db.Players.AsNoTracking()
                join u in db.Users on p.UserId equals u.Id
                where p.DeletedAt == null
                orderby p.DisplayName
                select new
                {
                    p.Id, p.DisplayName, u.Email, p.CreatedAt, p.LastSignInAt,
                    Leagues = p.Memberships
                        .OrderBy(m => m.League.Name)
                        .Select(m => new AdminPlayerLeague(m.LeagueId, m.League.Name, m.League.Status, m.Role))
                        .ToList()
                })
            .ToListAsync(ct);
        return rows.Select(r => new AdminPlayer(r.Id, r.DisplayName, r.Email ?? "", adminIds.Contains(r.Id), r.Id == me,
                r.CreatedAt, r.LastSignInAt, r.Leagues))
            .ToList();
    }

    /// <summary>Makes a player a site admin, or removes it. Not yourself (so there is always an admin).</summary>
    [HttpPut("players/{id:int}/admin")]
    public async Task<ActionResult<AdminPlayer>> SetAdmin(int id, SetAdminRequest request, CancellationToken ct)
    {
        var (player, user, problem) = await FindAccountAsync(id, ct);
        if (problem is not null) return problem;
        if (player!.Id == await currentPlayer.GetIdAsync(User, ct))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can't change your own admin role.");
        }

        var isAdmin = await userManager.IsInRoleAsync(user!, Roles.Admin);
        if (request.IsAdmin && !isAdmin) await userManager.AddToRoleAsync(user!, Roles.Admin);
        if (!request.IsAdmin && isAdmin) await userManager.RemoveFromRoleAsync(user!, Roles.Admin);
        // Their sign-in cookie still carries the old role: a new stamp makes it refresh within a minute.
        await userManager.UpdateSecurityStampAsync(user!);
        return await PlayerRowAsync(id, ct);
    }

    /// <summary>Makes a player a Manager or a Player in one of their leagues.</summary>
    [HttpPut("players/{id:int}/leagues/{leagueId:int}/role")]
    public async Task<ActionResult<AdminPlayer>> SetLeagueRole(int id, int leagueId, SetLeagueRoleRequest request, CancellationToken ct)
    {
        var (_, _, problem) = await FindAccountAsync(id, ct);
        if (problem is not null) return problem;
        var member = await db.LeagueMembers.SingleOrDefaultAsync(m => m.LeagueId == leagueId && m.PlayerId == id, ct);
        if (member is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "They aren't in that league.");
        }
        member.Role = request.Role;
        await db.SaveChangesAsync(ct);
        return await PlayerRowAsync(id, ct);
    }

    /// <summary>
    /// Makes a one-time password reset link (valid one day) for the admin to send. With SignOutEverywhere their
    /// password is removed first, which ends every session within a minute and blocks sign-in until they use the link.
    /// </summary>
    [HttpPost("players/{id:int}/password-reset")]
    public async Task<ActionResult<PasswordResetLink>> PasswordReset(int id, PasswordResetRequest request, CancellationToken ct)
    {
        var (_, user, problem) = await FindAccountAsync(id, ct);
        if (problem is not null) return problem;

        if (request.SignOutEverywhere)
        {
            if (await userManager.HasPasswordAsync(user!)) await userManager.RemovePasswordAsync(user!);
            await userManager.UpdateSecurityStampAsync(user!);
        }
        // Made after any stamp change: the token is tied to the current stamp.
        var token = await userManager.GeneratePasswordResetTokenAsync(user!);
        var url = $"/reset-password?u={Uri.EscapeDataString(user!.Id)}&t={Uri.EscapeDataString(token)}";
        return new PasswordResetLink(url, DateTime.UtcNow.Add(tokenOptions.Value.TokenLifespan), request.SignOutEverywhere);
    }

    /// <summary>
    /// Deletes an account. They can no longer sign in (email scrubbed, no password, locked, roles removed) and their
    /// unplayed games are cancelled, and results waiting for them to confirm are confirmed automatically (Elo and
    /// points apply as usual). Their rosters, paint submissions and photos, notifications and waiting invites
    /// are deleted. The player row stays as "Deleted player", with its memberships, so games already played,
    /// standings and Elo don't change. Not yourself.
    /// </summary>
    [HttpDelete("players/{id:int}")]
    public async Task<IActionResult> DeletePlayer(int id, CancellationToken ct)
    {
        var (player, user, problem) = await FindAccountAsync(id, ct);
        if (problem is not null) return problem;
        if (player!.Id == await currentPlayer.GetIdAsync(User, ct))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can't delete your own account.");
        }

        // Nobody else can confirm a result that waits on them, and it would lock the opponent's roster for good.
        // Done before the delete's transaction: ConfirmAsync runs its own. Disputed results are left for a manager.
        var waitingOnThem = await db.Matches
            .Where(m => m.Status == MatchStatus.Played && m.SubmittedAt != null && m.ConfirmedAt == null &&
                        m.SubmittedBy != id && (m.Player1Id == id || m.Player2Id == id))
            .Select(m => m.Id)
            .ToListAsync(ct);
        foreach (var matchId in waitingOnThem)
        {
            await workflow.ConfirmAsync(matchId, null, ct);
        }

        var now = DateTime.UtcNow;
        var paintPhotoIds = await db.Database.SqlQueryRaw<string>(
                "SELECT BeforePhotoId AS Value FROM PaintSubmissions WHERE PlayerId = {0} AND BeforePhotoId IS NOT NULL " +
                "UNION SELECT AfterPhotoId FROM PaintSubmissions WHERE PlayerId = {0} AND AfterPhotoId IS NOT NULL", id)
            .ToListAsync(ct);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            const string unplayed = "(SELECT Id FROM Matches WHERE Status = 'Scheduled' AND SubmittedAt IS NULL AND (Player1Id = {0} OR Player2Id = {0}))";
            string[] steps =
            [
                // Their opponents' open to-dos about games that won't be played are done.
                $"UPDATE Notifications SET ResolvedAt = {{1}} WHERE ResolvedAt IS NULL AND MatchId IN {unplayed}",
                $"UPDATE Matches SET Status = 'Cancelled' WHERE Id IN {unplayed}",
                "DELETE FROM Notifications WHERE RecipientPlayerId = {0}",
                "UPDATE Invites SET RevokedAt = {1} WHERE InvitedPlayerId = {0} AND UsedAt IS NULL AND RevokedAt IS NULL AND DeclinedAt IS NULL",
                "DELETE FROM PhaseRosters WHERE PlayerId = {0}",
                "DELETE FROM PaintSubmissions WHERE PlayerId = {0}",
                "UPDATE LeagueMembers SET Role = 'Player' WHERE PlayerId = {0}",
            ];
            var stamp = now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            foreach (var sql in steps)
            {
                await db.Database.ExecuteSqlRawAsync(sql, [id, stamp], ct);
            }
            await DeletePhotoRowsAsync(paintPhotoIds, ct);

            player.DisplayName = DeletedName;
            player.AvatarUrl = null;
            player.Bio = null;
            player.DeletedAt = now;
            await db.SaveChangesAsync(ct);

            // The sign-in: no usable email, no password, locked for good, no roles, every session ended.
            var gone = $"deleted-{player.Id}-{Guid.NewGuid():N}@deleted.invalid";
            user!.Email = gone;
            user.UserName = gone;
            user.EmailConfirmed = false;
            user.PasswordHash = null;
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            var roles = await userManager.GetRolesAsync(user);
            if (roles.Count > 0) await userManager.RemoveFromRolesAsync(user, roles);
            await userManager.UpdateSecurityStampAsync(user);   // also saves the fields above
            await tx.CommitAsync(ct);
        }
        DeletePhotoFiles(paintPhotoIds);
        return NoContent();
    }

    // ---------------- Helpers ----------------

    private IQueryable<AdminLeague> LeagueRows(int? onlyId = null) =>
        db.Leagues.AsNoTracking().Where(l => onlyId == null || l.Id == onlyId).Select(l => new AdminLeague(
            l.Id, l.Name, l.Status, l.StartDate,
            // The league's own end date; for a finished league without one, its last phase's. A running league has
            // none yet (Max skips the phases still open, so it would pick an earlier phase's end).
            l.EndDate ?? (l.Status == LeagueStatus.Finished ? l.Phases.Max(p => p.EndDate) : null),
            l.Members.Count,
            l.Members.Where(m => m.Role == MemberRole.Manager && m.Player.DeletedAt == null)
                .OrderBy(m => m.Player.DisplayName).Select(m => m.Player.DisplayName).ToList(),
            l.Phases.Count,
            l.Phases.Where(p => p.Status == PhaseStatus.Active).Select(p => (int?)p.PhaseNumber).FirstOrDefault(),
            l.UsesPhases));

    private async Task<ActionResult<AdminPlayer>> PlayerRowAsync(int id, CancellationToken ct) =>
        (await Players(ct)).Value!.Single(p => p.Id == id);

    private async Task<(Player? Player, IdentityUser? User, ActionResult? Problem)> FindAccountAsync(int id, CancellationToken ct)
    {
        var player = await db.Players.SingleOrDefaultAsync(p => p.Id == id && p.DeletedAt == null, ct);
        var user = player is null ? null : await userManager.FindByIdAsync(player.UserId);
        return player is null || user is null
            ? (null, null, Problem(statusCode: StatusCodes.Status404NotFound, title: "Player not found."))
            : (player, user, null);
    }

    private async Task DeletePhotoRowsAsync(List<string> ids, CancellationToken ct)
    {
        foreach (var chunk in ids.Chunk(100))
        {
            var names = chunk.Select((_, i) => "@p" + i).ToArray();
            var parameters = chunk.Select((v, i) => new SqliteParameter("@p" + i, v)).ToArray<object>();
            await db.Database.ExecuteSqlRawAsync($"DELETE FROM Photos WHERE Id IN ({string.Join(", ", names)})", parameters, ct);
        }
    }

    private void DeletePhotoFiles(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            if (Guid.TryParse(id, out var guid)) photos.Delete(guid);
        }
    }
}
