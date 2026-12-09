using LeagueApi.Data.Enums;

namespace LeagueApi.Data.Entities;

/// <summary>Leagues: top-level container. The Elo K-factor lives on each phase.</summary>
public class League
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string GameSystem { get; set; } = "Warhammer 40,000";
    public LeagueStatus Status { get; set; } = LeagueStatus.Draft;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public double StartingElo { get; set; } = 1500;
    /// <summary>VP awarded to the present player in a no-show (the absent player gets 0).</summary>
    public int NoShowWinnerScore { get; set; } = 80;
    public int? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<LeaguePhase> Phases { get; set; } = new List<LeaguePhase>();
    public ICollection<LeagueMember> Members { get; set; } = new List<LeagueMember>();
    public ICollection<LeagueRule> Rules { get; set; } = new List<LeagueRule>();
    public ICollection<Match> Matches { get; set; } = new List<Match>();
}
