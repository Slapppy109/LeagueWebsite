namespace LeagueApi.Data.Entities;

/// <summary>PhasePaintPoints: paint points a manager awards at the end of a phase (max = LeaguePhase.MaxPaintPoints).</summary>
public class PhasePaintPoint
{
    public int Id { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public int PointsAwarded { get; set; }
    public int ConfirmedBy { get; set; }
    public DateTime ConfirmedAt { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }

    public LeaguePhase Phase { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
