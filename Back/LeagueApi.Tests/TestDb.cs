using LeagueApi.Data;
using LeagueApi.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueApi.Tests;

/// <summary>A clock the test sets by hand.</summary>
public sealed class TestClock(DateTime nowUtc) : TimeProvider
{
    public DateTime NowUtc { get; set; } = nowUtc;
    public override DateTimeOffset GetUtcNow() => new(NowUtc, TimeSpan.Zero);
}

/// <summary>
/// A private in-memory SQLite database built from the real schema (Database/00_run_all.sql and the files it reads), so
/// the services run against the same tables, checks and indexes as the site. Optionally loaded with Seed/DevTestData.sql.
/// </summary>
public sealed class TestDb : IDisposable
{
    public static readonly string DatabaseFolder = FindDatabaseFolder();

    public SqliteConnection Connection { get; } = new("Data Source=:memory:;Foreign Keys=True");
    public TestClock Clock { get; }

    public TestDb(DateTime nowUtc, bool seed = false)
    {
        var seedFile = Path.Combine(DatabaseFolder, "Seed", "DevTestData.sql");
        // The seed is git-ignored (it holds the shared test password), so a fresh clone doesn't have it.
        if (seed) Assert.SkipUnless(File.Exists(seedFile), "Database/Seed/DevTestData.sql isn't here (it's git-ignored).");
        Clock = new TestClock(nowUtc);
        Connection.Open();
        // 00_run_all.sql as sqlite3 runs it: each ".read" file in turn, and its own statements (the schema version).
        var own = new System.Text.StringBuilder();
        foreach (var line in File.ReadLines(Path.Combine(DatabaseFolder, "00_run_all.sql")))
        {
            if (line.StartsWith(".read ")) Exec(File.ReadAllText(Path.Combine(DatabaseFolder, line[6..].Trim())));
            else own.AppendLine(line);
        }
        Exec(own.ToString());
        if (seed) Exec(File.ReadAllText(seedFile));
    }

    public LeagueDbContext NewContext() =>
        new(new DbContextOptionsBuilder<LeagueDbContext>().UseSqlite(Connection).Options);

    public MatchWorkflow Workflow(LeagueDbContext db) => new(db, NullLogger<MatchWorkflow>.Instance, Clock);

    public MatchPairing Pairing(LeagueDbContext db) => new(db, Workflow(db), NullLogger<MatchPairing>.Instance, Clock);

    public void Exec(string sql)
    {
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public long Count(string sql)
    {
        using var command = Connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    public void Dispose() => Connection.Dispose();

    private static string FindDatabaseFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Database");
            if (File.Exists(Path.Combine(candidate, "00_run_all.sql"))) return candidate;
        }
        throw new DirectoryNotFoundException("Database/00_run_all.sql not found above the test folder.");
    }
}
