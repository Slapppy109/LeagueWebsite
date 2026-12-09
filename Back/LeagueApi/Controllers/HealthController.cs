using LeagueApi.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Controllers;

/// <summary>
/// Checks that the API is running and can read the database. Open to everyone (no sign-in needed).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/[controller]")]
public class HealthController(LeagueDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        string database;
        try
        {
            // Reads one row from a real table, so this also fails if the schema scripts haven't been run.
            await db.Leagues.AnyAsync(cancellationToken);
            database = "ok";
        }
        catch (SqliteException ex)
        {
            database = ex.Message;
        }

        return Ok(new
        {
            Status = "ok",
            Database = database,
            ServerTimeUtc = DateTime.UtcNow
        });
    }
}
