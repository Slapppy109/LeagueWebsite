using LeagueApi.Data.Enums;

namespace LeagueApi.Data.Entities;

/// <summary>LeaguePhases: a growth-league phase (500 / 1000 / 1500 / 2000) and its scoring rules.</summary>
public class LeaguePhase
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int PhaseNumber { get; set; }
    public string Name { get; set; } = null!;
    public int PointsLimit { get; set; }
    /// <summary>League points (LP) for a win.</summary>
    public int WinPoints { get; set; } = 3;
    public int LossPoints { get; set; } = 1;
    public int DrawPoints { get; set; } = 2;
    public int MaxPaintPoints { get; set; } = 3;
    public double EloKFactor { get; set; } = 10;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public PhaseStatus Status { get; set; } = PhaseStatus.Upcoming;

    public League League { get; set; } = null!;
    public ICollection<Match> Matches { get; set; } = new List<Match>();
}
