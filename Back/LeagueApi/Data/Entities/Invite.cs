namespace LeagueApi.Data.Entities;

/// <summary>Invites: single-use registration codes. Only the SHA-256 hash (64 lowercase hex chars) is stored.</summary>
public class Invite
{
    public int Id { get; set; }
    public string CodeHash { get; set; } = null!;
    /// <summary>League the new user auto-joins on signup.</summary>
    public int? LeagueId { get; set; }
    /// <summary>Who the invite is for, as the manager wrote it (up to 100 characters).</summary>
    public string? Note { get; set; }
    public string CreatedByUserId { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public string? UsedByUserId { get; set; }
    /// <summary>Set when a manager cancels the invite before it is used.</summary>
    public DateTime? RevokedAt { get; set; }
    /// <summary>Set when "New link" replaced this invite with another one.</summary>
    public int? ReplacedByInviteId { get; set; }
    /// <summary>Direct invite: the existing player it was sent to (their bell and My leagues page). Null for link invites.</summary>
    public int? InvitedPlayerId { get; set; }
    /// <summary>Direct invite: set when the player chose Decline.</summary>
    public DateTime? DeclinedAt { get; set; }

    public League? League { get; set; }
}
