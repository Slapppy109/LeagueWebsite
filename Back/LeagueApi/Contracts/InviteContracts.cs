using System.ComponentModel.DataAnnotations;
using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

public static class InviteRules
{
    public const int NoteMaxLength = 100;
    /// <summary>How long a link made with "New link" lasts.</summary>
    public const int RegeneratedLinkDays = 7;
}

/// <summary>Worked out from the invite's dates, not stored.</summary>
public enum InviteStatus
{
    /// <summary>Not used yet and still valid ("Waiting" on the page).</summary>
    Pending,
    /// <summary>A player signed up with it ("Joined").</summary>
    Accepted,
    Expired,
    /// <summary>Cancelled by a manager, or replaced by a new link.</summary>
    Revoked,
    /// <summary>Direct invite the player turned down.</summary>
    Declined
}

public class CreateInviteRequest
{
    /// <summary>League the new player joins automatically. Null = no league (admins only).</summary>
    public int? LeagueId { get; set; }

    [Range(1, 30)]
    public int ExpiresInDays { get; set; } = 7;

    /// <summary>Optional: who the invite is for. Only managers see it.</summary>
    [MaxLength(InviteRules.NoteMaxLength)]
    public string? Note { get; set; }

    /// <summary>
    /// Optional: send it straight to a player who already has an account (pick from GET /api/invites/candidates).
    /// They get it in their bell and on My leagues; no link is made. Needs a LeagueId.
    /// </summary>
    public int? InvitedPlayerId { get; set; }
}

/// <summary>
/// Returned once when an invite is created: the plain code is never stored, so it can't be shown again.
/// Code is null for a direct invite (it goes to the player's bell instead).
/// </summary>
public record CreatedInvite(int Id, string? Code, int? LeagueId, string? Note, DateTime ExpiresAt,
    int? InvitedPlayerId = null, string? InvitedPlayerName = null);

public record InviteSummary(
    int Id,
    int? LeagueId,
    string? LeagueName,
    string? Note,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? UsedAt,
    string? UsedBy,
    int? UsedByPlayerId,
    DateTime? RevokedAt,
    int? ReplacedByInviteId,
    int? InvitedPlayerId,
    string? InvitedPlayerName,
    DateTime? DeclinedAt,
    InviteStatus Status,
    bool CanRegenerate,
    bool CanRevoke);

/// <summary>What the current user may create invites for.</summary>
public record InviteOptions(bool CanInviteWithoutLeague, List<InviteLeagueOption> Leagues);

public record InviteLeagueOption(int Id, string Name, LeagueStatus Status);

/// <summary>A player who already has an account and could be invited straight to the league.</summary>
public record InviteCandidate(int PlayerId, string DisplayName, string SharedLeagues);

/// <summary>What the invite pages show about the league.</summary>
public record InviteLeagueInfo(
    int Id, string Name, string GameSystem, LeagueStatus Status, int PlayerCount, DateOnly? StartDate,
    int? CurrentPhaseNumber, int PhaseCount, int? PointsLimit, double StartingElo, bool UsesPhases);

/// <summary>The signed-in player, when the invite page is opened by someone who already has an account.</summary>
public record InviteSignedInAs(string DisplayName, string Email, List<string> OtherLeagues);

/// <summary>
/// GET /api/invites/preview?code=... for the page an invite link opens.
/// Status: Valid, Expired, Revoked (also replaced by a new link), Used or NotFound.
/// League and InvitedBy are filled for every status except NotFound. CreatesAccountOnly: an invite that joins no
/// league, so a signed-in player can't accept it. AlreadyMember: the signed-in player is already in the league.
/// </summary>
public record InvitePreview(
    string Status, InviteLeagueInfo? League, string? InvitedBy, string? InvitedByRole, DateTime? ExpiresAt,
    bool CreatesAccountOnly, InviteSignedInAs? SignedInAs, bool AlreadyMember);

public class AcceptInviteRequest
{
    [Required, MaxLength(40)]
    public string Code { get; set; } = "";
}

/// <summary>Returned after joining a league from an invite.</summary>
public record JoinedLeague(int LeagueId, string LeagueName);

/// <summary>A direct invite waiting for the signed-in player (My leagues banner).</summary>
public record InviteForMe(int Id, InviteLeagueInfo League, string InvitedBy, DateTime CreatedAt, DateTime ExpiresAt);
