using LeagueApi.Data.Entities;
using LeagueApi.Data.Views;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Data;

/// <summary>
/// EF Core context for the league database.
/// The schema comes from the SQL scripts in Database (not from EF migrations), so this model only
/// describes the existing tables and views. Never call Database.EnsureCreated() or Migrate() on it.
/// It inherits the ASP.NET Identity tables (AspNetUsers, AspNetRoles ...) from IdentityDbContext;
/// those are created by Database/Tables/Identity.sql.
/// </summary>
public class LeagueDbContext(DbContextOptions<LeagueDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    /// <summary>
    /// The schema version this API needs: SQLite's PRAGMA user_version, set by Database/00_run_all.sql and raised by
    /// each script in Database/Migrations. Raise all three together.
    /// </summary>
    public const int DatabaseVersion = 1;

    /// <summary>Null when the database's schema version is the one this API needs; otherwise what to do about it.</summary>
    public async Task<string?> SchemaProblemAsync(CancellationToken ct = default)
    {
        var version = await Database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version").SingleAsync(ct);
        if (version == DatabaseVersion) return null;
        if (version == 0)
            return "The database has no schema version (it was built before versions were recorded). Rebuild it from " +
                   "Database/00_run_all.sql, or, if it was built from the scripts of 2026-12-17 or later, mark it with " +
                   $"sqlite3 league.db \"PRAGMA user_version = {DatabaseVersion}\". See Database/README.md.";
        return version < DatabaseVersion
            ? $"The database is at schema version {version} but this API needs {DatabaseVersion}: run the scripts in " +
              $"Database/Migrations numbered {version + 1} to {DatabaseVersion}, in order (see Database/README.md)."
            : $"The database is at schema version {version}, newer than this API ({DatabaseVersion}): update the API.";
    }

    public DbSet<Player> Players => Set<Player>();
    public DbSet<League> Leagues => Set<League>();
    public DbSet<LeaguePhase> LeaguePhases => Set<LeaguePhase>();
    public DbSet<LeagueMember> LeagueMembers => Set<LeagueMember>();
    /// <summary>Rules imported as Markdown on the Manage page, one row per version (Tables/RuleVersions.sql, migration 009).</summary>
    public DbSet<RuleVersion> RuleVersions => Set<RuleVersion>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<PhaseRound> PhaseRounds => Set<PhaseRound>();
    public DbSet<MatchArmy> MatchArmies => Set<MatchArmy>();
    public DbSet<RatingHistoryEntry> RatingHistory => Set<RatingHistoryEntry>();
    public DbSet<PhaseRoster> PhaseRosters => Set<PhaseRoster>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<PaintSubmission> PaintSubmissions => Set<PaintSubmission>();
    public DbSet<PhasePaintPoint> PhasePaintPoints => Set<PhasePaintPoint>();
    public DbSet<PointAdjustment> PointAdjustments => Set<PointAdjustment>();
    public DbSet<Notification> Notifications => Set<Notification>();

    // Read-only views
    public DbSet<LeagueStandingRow> LeagueStandings => Set<LeagueStandingRow>();
    public DbSet<PlayerRecordRow> PlayerRecords => Set<PlayerRecordRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        // Applies to DateTime and DateTime? properties.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity's own tables first.
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LeagueDbContext).Assembly);

        // The league tables have no cascading deletes, so stop EF from cascading deletes of tracked rows too.
        // (Identity's tables keep their cascades, which match Identity.sql.)
        var leagueForeignKeys = modelBuilder.Model.GetEntityTypes()
            .Where(t => t.ClrType.Namespace?.StartsWith("LeagueApi.") == true)
            .SelectMany(t => t.GetForeignKeys());
        foreach (var foreignKey in leagueForeignKeys)
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
