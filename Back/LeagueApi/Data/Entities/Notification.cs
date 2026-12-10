namespace LeagueApi.Data.Entities;

/// <summary>
/// Notifications: in-app only. ActionRequired rows act as a to-do list (e.g. confirm a match result);
/// ResolvedAt is set when the action is done.
/// </summary>
public class Notification
{
    public int Id { get; set; }
    public int RecipientPlayerId { get; set; }
    public int LeagueId { get; set; }
    /// <summary>e.g. MatchConfirmationRequested, MatchConfirmed, MatchDisputed, PaintPointsAwarded, PointsAdjusted ...</summary>
    public string Type { get; set; } = null!;
    public string Message { get; set; } = null!;
    public int? MatchId { get; set; }
    public int? PhaseId { get; set; }
    /// <summary>The invite a LeagueInviteReceived / InviteAccepted / InviteDeclined notification is about.</summary>
    public int? InviteId { get; set; }
    public bool ActionRequired { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
    public DateTime? ResolvedAt { get; set; }

    public Player Recipient { get; set; } = null!;
    public Match? Match { get; set; }
}
