namespace LeagueApi.Data.Entities;

/// <summary>PointAdjustments: public, signed league-point changes (negative = deduction). Revoked, never deleted.</summary>
public class PointAdjustment
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public int Points { get; set; }
    public string Reason { get; set; } = null!;
    public int IssuedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? MatchId { get; set; }
    public DateTime? RevokedAt { get; set; }
    public int? RevokedBy { get; set; }

    public LeaguePhase Phase { get; set; } = null!;
    public Player Player { get; set; } = null!;
    public Match? Match { get; set; }
}
