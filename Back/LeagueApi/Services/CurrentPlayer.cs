using System.Security.Claims;
using LeagueApi.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Services;

/// <summary>Finds the Player row of the signed-in user.</summary>
public class CurrentPlayer(LeagueDbContext db, UserManager<IdentityUser> userManager)
{
    public async Task<int?> GetIdAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(user);
        if (userId is null) return null;
        return await db.Players
            .Where(p => p.UserId == userId)
            .Select(p => (int?)p.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
