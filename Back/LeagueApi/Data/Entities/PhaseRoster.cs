namespace LeagueApi.Data.Entities;

/// <summary>PhaseRosters: a player's current army list for a phase. IsLocked is the manager override.</summary>
public class PhaseRoster
{
    public int Id { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public string Faction { get; set; } = null!;
    public string? Detachment { get; set; }
    public string? ListText { get; set; }
    public string? ListUrl { get; set; }
    public int TotalPoints { get; set; }
    public bool IsLocked { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public LeaguePhase Phase { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
