using System.ComponentModel.DataAnnotations;
using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

// The Admin page (site admins only): every league and every account.

/// <summary>A league as the Admin page lists it. EndDate: the league's own, else its last phase's.</summary>
public record AdminLeague(
    int Id, string Name, LeagueStatus Status, DateOnly? StartDate, DateOnly? EndDate,
    int PlayerCount, List<string> Managers, int PhaseCount, int? CurrentPhaseNumber);

/// <summary>An account. Leagues: the ones they're in, with their role there.</summary>
public record AdminPlayer(
    int Id, string DisplayName, string Email, bool IsAdmin, bool IsYou,
    DateTime JoinedAt, DateTime? LastSignInAt, List<AdminPlayerLeague> Leagues);

public record AdminPlayerLeague(int LeagueId, string Name, LeagueStatus Status, MemberRole Role);

public class CreateLeagueRequest
{
    [Required, StringLength(80, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required, StringLength(60)]
    public string GameSystem { get; set; } = "Warhammer 40,000";

    public DateOnly? StartDate { get; set; }

    [Range(100, 3000)]
    public double StartingElo { get; set; } = 1500;

    /// <summary>Optional: this player joins the league as its manager.</summary>
    public int? ManagerPlayerId { get; set; }

    /// <summary>Points limit of each phase, in order (Phase 1, Phase 2, ...). Scoring starts at the usual defaults.</summary>
    [Required, MinLength(1), MaxLength(12)]
    public List<int> PhasePoints { get; set; } = [];
}

public class SetAdminRequest
{
    public bool IsAdmin { get; set; }
}

public class SetLeagueRoleRequest
{
    public MemberRole Role { get; set; }
}

public class PasswordResetRequest
{
    /// <summary>Also sign them out everywhere and stop their old password working until they set a new one.</summary>
    public bool SignOutEverywhere { get; set; }
}

/// <summary>Url is the site path to send them (the page adds its own address). Shown once.</summary>
public record PasswordResetLink(string Url, DateTime ExpiresAt, bool SignedOut);
