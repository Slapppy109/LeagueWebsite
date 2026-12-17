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
    /// <summary>False: a league of rounds only. It still has one phase (games, standings and rosters need one); pages hide it.</summary>
    public bool UsesPhases { get; set; } = true;
    /// <summary>Days in each round, as set when the league was created (null for older leagues).</summary>
    public int? RoundLengthDays { get; set; }
    /// <summary>Pairings: round robin until the first phase whose points limit is at least this, then Swiss.</summary>
    public int SwissFromPoints { get; set; } = 2000;
    /// <summary>A manager's change to the plan: Swiss from this round of the league (null: from SwissFromPoints).</summary>
    public int? SwissStartRound { get; set; }
    public int? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<LeaguePhase> Phases { get; set; } = new List<LeaguePhase>();
    public ICollection<LeagueMember> Members { get; set; } = new List<LeagueMember>();
    public ICollection<LeagueRule> Rules { get; set; } = new List<LeagueRule>();
    public ICollection<Match> Matches { get; set; } = new List<Match>();
}
