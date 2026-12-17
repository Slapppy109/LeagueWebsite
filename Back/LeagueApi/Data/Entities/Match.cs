using LeagueApi.Data.Enums;

namespace LeagueApi.Data.Entities;

/// <summary>
/// Matches: one row per game (played or no-show).
/// VP = victory points scored in the game. LP = league points, frozen when the match is confirmed.
/// Setting ConfirmedAt locks the match.
/// </summary>
public class Match
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int PhaseId { get; set; }
    /// <summary>The round of the phase this game belongs to (1, 2, 3 ...). Its dates are in PhaseRounds.</summary>
    public int RoundNumber { get; set; } = 1;
    public int Player1Id { get; set; }
    public int Player2Id { get; set; }
    public MatchStatus Status { get; set; } = MatchStatus.Scheduled;
    public DateTime? PlayedAt { get; set; }
    public string? MissionName { get; set; }
    public int? Player1VP { get; set; }
    public int? Player2VP { get; set; }
    /// <summary>Null on a played match means a draw.</summary>
    public int? WinnerId { get; set; }
    public MatchResultType ResultType { get; set; } = MatchResultType.Played;
    public int? NoShowPlayerId { get; set; }
    public int? Player1LP { get; set; }
    public int? Player2LP { get; set; }
    public int? SubmittedBy { get; set; }
    /// <summary>Starts the 48-hour auto-confirm clock.</summary>
    public DateTime? SubmittedAt { get; set; }
    public int? ConfirmedBy { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public bool AutoConfirmed { get; set; }
    public string? BattleReportUrl { get; set; }
    public string? Notes { get; set; }
    /// <summary>The player who disputed the result, when and why (kept once a manager settles it).</summary>
    public int? DisputedBy { get; set; }
    public DateTime? DisputedAt { get; set; }
    public string? DisputeReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public League League { get; set; } = null!;
    public LeaguePhase Phase { get; set; } = null!;
    public Player Player1 { get; set; } = null!;
    public Player Player2 { get; set; } = null!;
    public Player? Winner { get; set; }
    public ICollection<MatchArmy> Armies { get; set; } = new List<MatchArmy>();
    public ICollection<Photo> Photos { get; set; } = new List<Photo>();
}
