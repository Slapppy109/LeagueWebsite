namespace LeagueApi.Data.Entities;

/// <summary>
/// PhaseRounds: a round of a phase and when it must be played by. Games belong to a round through
/// Matches (PhaseId, RoundNumber); a round with no row here simply has no dates.
/// </summary>
public class PhaseRound
{
    public int Id { get; set; }
    public int PhaseId { get; set; }
    public int RoundNumber { get; set; }
    public DateOnly? StartsOn { get; set; }
    /// <summary>The "play by" deadline (UTC).</summary>
    public DateTime? PlayBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public LeaguePhase Phase { get; set; } = null!;
}
