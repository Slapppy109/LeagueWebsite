namespace LeagueApi.Data.Views;

/// <summary>Row of vw_PlayerRecord: a player's win/loss/draw record in one phase (no-shows counted separately).</summary>
public class PlayerRecordRow
{
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }
    public int Draws { get; set; }
    public int WinsByDefault { get; set; }
    public int NoShows { get; set; }
}
