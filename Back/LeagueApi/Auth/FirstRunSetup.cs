using LeagueApi.Data;
using LeagueApi.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Auth;

/// <summary>
/// Runs once at startup:
/// - makes sure the Admin role exists;
/// - while nobody has registered yet, creates a fresh one-time admin invite and writes the code to the log.
///   Whoever registers with it becomes the site admin. Restarting the API before anyone registers
///   cancels the previous first-run code and prints a new one (the old one can't be shown again, only its hash is stored).
/// </summary>
public static class FirstRunSetup
{
    private static readonly TimeSpan FirstRunInviteLifetime = TimeSpan.FromHours(24);

    public static async Task RunAsync(IServiceProvider services, string registerPageUrl)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("FirstRunSetup");
        var db = services.GetRequiredService<LeagueDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();

        try
        {
            if (!await roleManager.RoleExistsAsync(Roles.Admin))
            {
                await roleManager.CreateAsync(new IdentityRole(Roles.Admin));
            }

            if (await userManager.Users.AnyAsync())
            {
                return;
            }

            var now = DateTime.UtcNow;

            // Cancel any earlier first-run invites that were never used.
            var oldInvites = await db.Invites
                .Where(i => i.CreatedByUserId == InviteCodes.SystemCreator && i.UsedAt == null)
                .ToListAsync();
            foreach (var old in oldInvites.Where(i => i.RevokedAt == null && i.ExpiresAt > now))
            {
                old.RevokedAt = now;
            }

            var code = InviteCodes.Generate();
            db.Invites.Add(new Invite
            {
                CodeHash = InviteCodes.Hash(code),
                CreatedByUserId = InviteCodes.SystemCreator,
                CreatedAt = now,
                ExpiresAt = now.Add(FirstRunInviteLifetime)
            });
            await db.SaveChangesAsync();

            logger.LogWarning(
                "No users yet. First-run admin invite code: {Code} (valid for 24 hours). Register at {Url}?code={Code}",
                code, registerPageUrl, code);
        }
        catch (SqliteException ex)
        {
            // Don't crash: /api/health will show the database problem.
            logger.LogError(ex, "First-run setup skipped: the database isn't ready. Run Database/00_run_all.sql.");
        }
    }
}
