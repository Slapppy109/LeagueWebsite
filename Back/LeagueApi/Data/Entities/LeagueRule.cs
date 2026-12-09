namespace LeagueApi.Data.Entities;

/// <summary>LeagueRules: ordered rule text shown on the league's Rules tab.</summary>
public class LeagueRule
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public string Title { get; set; } = null!;
    public string Body { get; set; } = null!;
    public int SortOrder { get; set; }

    public League League { get; set; } = null!;
}
