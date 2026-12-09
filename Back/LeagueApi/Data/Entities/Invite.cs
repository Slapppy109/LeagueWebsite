namespace LeagueApi.Data.Entities;

/// <summary>Invites: single-use registration codes. Only the SHA-256 hash (64 lowercase hex chars) is stored.</summary>
public class Invite
{
    public int Id { get; set; }
    public string CodeHash { get; set; } = null!;
    /// <summary>League the new user auto-joins on signup.</summary>
    public int? LeagueId { get; set; }
    public string CreatedByUserId { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public string? UsedByUserId { get; set; }

    public League? League { get; set; }
}
