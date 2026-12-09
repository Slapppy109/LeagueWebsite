namespace LeagueApi.Data.Entities;

/// <summary>RatingHistory: one row per player per confirmed, played match (none for no-shows).</summary>
public class RatingHistoryEntry
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public int MatchId { get; set; }
    public double RatingBefore { get; set; }
    public double RatingAfter { get; set; }
    public double Delta { get; set; }
    public double? KFactorUsed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Player Player { get; set; } = null!;
    public Match Match { get; set; } = null!;
    public LeaguePhase Phase { get; set; } = null!;
}
