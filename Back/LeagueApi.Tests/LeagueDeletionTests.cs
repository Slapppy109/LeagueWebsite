using System.Text.RegularExpressions;
using LeagueApi.Services;

namespace LeagueApi.Tests;

/// <summary>Deleting a league (Admin page) reaches every table that points at it, and works on the full test data.</summary>
public class LeagueDeletionTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Every_table_that_points_at_a_league_has_a_deletion_step()
    {
        using var db = new TestDb(Now);
        var references = ForeignKeys(db);

        // Leagues, then every table pointing at one already in the set, until nothing new is added.
        var inLeague = new HashSet<string> { "Leagues" };
        bool added;
        do
        {
            added = false;
            foreach (var (table, targets) in references)
            {
                if (!inLeague.Contains(table) && targets.Overlaps(inLeague)) added |= inLeague.Add(table);
            }
        } while (added);

        var missing = inLeague.Where(t => !LeagueDeletion.Steps.Any(s => Regex.IsMatch(s, $@"\b(FROM|UPDATE) {t}\b"))).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public async Task Deleting_the_seeded_league_removes_it_and_leaves_the_others()
    {
        using var db = new TestDb(Now, seed: true);
        var otherMatches = db.Count("SELECT COUNT(*) FROM Matches WHERE LeagueId <> 1");
        await using var context = db.NewContext();

        var photoIds = await LeagueDeletion.DeleteAsync(context, 1, TestContext.Current.CancellationToken);

        Assert.NotEmpty(photoIds);   // the seed's paint photos
        Assert.Equal(0, db.Count("SELECT COUNT(*) FROM Leagues WHERE Id = 1"));
        Assert.Equal(0, db.Count("SELECT COUNT(*) FROM Matches WHERE LeagueId = 1"));
        Assert.Equal(0, db.Count("SELECT COUNT(*) FROM Notifications WHERE LeagueId = 1"));
        Assert.Equal(otherMatches, db.Count("SELECT COUNT(*) FROM Matches"));
        Assert.Equal(0, db.Count("SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    /// <summary>Each table and the tables its foreign keys point at.</summary>
    private static Dictionary<string, HashSet<string>> ForeignKeys(TestDb db)
    {
        var result = new Dictionary<string, HashSet<string>>();
        using var command = db.Connection.CreateCommand();
        command.CommandText = "SELECT m.name, f.\"table\" FROM sqlite_master m JOIN pragma_foreign_key_list(m.name) f WHERE m.type = 'table'";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var table = reader.GetString(0);
            if (!result.TryGetValue(table, out var targets)) result[table] = targets = [];
            targets.Add(reader.GetString(1));
        }
        return result;
    }
}
