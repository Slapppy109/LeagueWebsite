namespace LeagueApi.Data.Views;

/// <summary>Row of vw_PlayerMatchPoints: league points one player got from one confirmed match.</summary>
public class PlayerMatchPointsRow
{
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    public int MatchId { get; set; }
    public int PlayerId { get; set; }
    public int Points { get; set; }
}
