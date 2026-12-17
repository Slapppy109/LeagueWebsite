namespace LeagueApi.Data.Entities;

/// <summary>RuleVersions: one imported version of a league's rules, as Markdown. The highest Version is the current one.</summary>
public class RuleVersion
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int Version { get; set; }
    public string FileName { get; set; } = null!;
    public string Markdown { get; set; } = null!;
    public int PublishedBy { get; set; }
    public DateTime PublishedAt { get; set; } = DateTime.UtcNow;
}
