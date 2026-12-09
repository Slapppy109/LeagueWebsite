using LeagueApi.Data.Enums;

namespace LeagueApi.Data.Entities;

/// <summary>LeagueMembers: a player's membership, role and single per-league Elo (carries across phases).</summary>
public class LeagueMember
{
    public int LeagueId { get; set; }
    public int PlayerId { get; set; }
    public MemberRole Role { get; set; } = MemberRole.Player;
    public double CurrentElo { get; set; } = 1500;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    public League League { get; set; } = null!;
    public Player Player { get; set; } = null!;
}
