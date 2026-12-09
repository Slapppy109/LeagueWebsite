namespace LeagueApi.Data.Views;

/// <summary>Row of vw_PhaseStandings: the leaderboard for one phase.</summary>
public class PhaseStandingRow
{
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    public int PhaseNumber { get; set; }
    public int PlayerId { get; set; }
    public string DisplayName { get; set; } = null!;
    public double CurrentElo { get; set; }
    public int MatchPoints { get; set; }
    public int PaintPoints { get; set; }
    public int AdjustmentPoints { get; set; }
    public int RawTotal { get; set; }
    public int TotalPoints { get; set; }
    public int Position { get; set; }
}
