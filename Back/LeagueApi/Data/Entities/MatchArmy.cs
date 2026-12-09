namespace LeagueApi.Data.Entities;

/// <summary>MatchArmies: snapshot of a player's roster, copied from PhaseRosters when a result is submitted.</summary>
public class MatchArmy
{
    public int MatchId { get; set; }
    public int PlayerId { get; set; }
    public string Faction { get; set; } = null!;
    public string? Detachment { get; set; }
    public string? ListText { get; set; }
    public string? ListUrl { get; set; }
    public int TotalPoints { get; set; }

    public Match Match { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
