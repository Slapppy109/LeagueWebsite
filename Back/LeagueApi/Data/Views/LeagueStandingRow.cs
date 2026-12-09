namespace LeagueApi.Data.Views;

/// <summary>Row of vw_LeagueStandings: the league leaderboard.</summary>
public class LeagueStandingRow
{
    public int LeagueId { get; set; }
    public int PlayerId { get; set; }
    public string DisplayName { get; set; } = null!;
    public double CurrentElo { get; set; }
    public int MatchPoints { get; set; }
    public int PaintPoints { get; set; }
    public int AdjustmentPoints { get; set; }
    /// <summary>Can be negative; TotalPoints is floored at 0.</summary>
    public int RawTotal { get; set; }
    public int TotalPoints { get; set; }
    public int Position { get; set; }
}
