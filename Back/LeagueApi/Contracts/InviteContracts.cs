using System.ComponentModel.DataAnnotations;
using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

public class CreateInviteRequest
{
    /// <summary>League the new player joins automatically. Null = no league (admins only).</summary>
    public int? LeagueId { get; set; }

    [Range(1, 30)]
    public int ExpiresInDays { get; set; } = 7;
}

/// <summary>Returned once when an invite is created: the plain code is never stored, so it can't be shown again.</summary>
public record CreatedInvite(int Id, string Code, int? LeagueId, DateTime ExpiresAt);

public record InviteSummary(
    int Id,
    int? LeagueId,
    string? LeagueName,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? UsedAt,
    string? UsedBy,
    string Status); // Active, Used or Expired

/// <summary>What the current user may create invites for.</summary>
public record InviteOptions(bool CanInviteWithoutLeague, List<InviteLeagueOption> Leagues);

public record InviteLeagueOption(int Id, string Name, LeagueStatus Status);
