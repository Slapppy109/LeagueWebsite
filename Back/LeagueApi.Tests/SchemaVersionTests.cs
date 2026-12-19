using LeagueApi.Data;

namespace LeagueApi.Tests;

/// <summary>The API refuses to start on a database whose schema version (PRAGMA user_version) isn't the one it needs.</summary>
public class DatabaseVersionTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task The_scripts_build_the_version_the_API_needs()
    {
        using var db = new TestDb(Now);
        await using var context = db.NewContext();

        Assert.Null(await context.SchemaProblemAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_database_without_a_version_is_told_how_to_fix_it()
    {
        using var db = new TestDb(Now);
        db.Exec("PRAGMA user_version = 0");
        await using var context = db.NewContext();

        var problem = await context.SchemaProblemAsync(TestContext.Current.CancellationToken);

        Assert.Contains($"PRAGMA user_version = {LeagueDbContext.DatabaseVersion}", problem);
    }
}
