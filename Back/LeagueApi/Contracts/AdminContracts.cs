using System.ComponentModel.DataAnnotations;
using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

// The Admin page (site admins only): every league and every account.

/// <summary>A league as the Admin page lists it. EndDate: the league's own, else its last phase's. UsesPhases false: rounds only.</summary>
public record AdminLeague(
    int Id, string Name, LeagueStatus Status, DateOnly? StartDate, DateOnly? EndDate,
    int PlayerCount, List<string> Managers, int PhaseCount, int? CurrentPhaseNumber, bool UsesPhases);

/// <summary>An account. Leagues: the ones they're in, with their role there.</summary>
public record AdminPlayer(
    int Id, string DisplayName, string Email, bool IsAdmin, bool IsYou,
    DateTime JoinedAt, DateTime? LastSignInAt, List<AdminPlayerLeague> Leagues);

public record AdminPlayerLeague(int LeagueId, string Name, LeagueStatus Status, MemberRole Role);

/// <summary>
/// The Create league form. The API draws the rounds from StartDate: each phase's rounds follow on from the last,
/// RoundLengthDays apart, and each round must be played by 11:59 PM on its last day in TimeZone (the admin's browser
/// time zone, e.g. "America/New_York"), stored as UTC. UsesPhases false: exactly one entry in Phases, which pages hide.
/// </summary>
public class CreateLeagueRequest
{
    /// <summary>The game systems a league can be for. Warhammer 40,000 only, for now.</summary>
    public static readonly string[] GameSystems = ["Warhammer 40,000"];

    [Required, StringLength(80, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required, StringLength(60)]
    public string GameSystem { get; set; } = "Warhammer 40,000";

    [Required(ErrorMessage = "Pick a start date.")]
    public DateOnly? StartDate { get; set; }

    [Range(100, 3000, ErrorMessage = "Starting Elo is 100 to 3000.")]
    public double StartingElo { get; set; } = 1500;

    /// <summary>Optional: this player joins the league as its manager.</summary>
    public int? ManagerPlayerId { get; set; }

    public bool UsesPhases { get; set; } = true;

    [Range(1, 60, ErrorMessage = "A round lasts 1 to 60 days.")]
    public int RoundLengthDays { get; set; } = 7;

    /// <summary>Pairings: round robin until the first phase at this points limit, then Swiss (ignored without phases).</summary>
    [Range(500, 3000, ErrorMessage = "Swiss from is 500 to 3000 points.")]
    public int SwissFromPoints { get; set; } = 2000;

    /// <summary>IANA time zone of the admin's browser; the round deadlines are 11:59 PM there.</summary>
    [Required(ErrorMessage = "The time zone is missing."), StringLength(64)]
    public string TimeZone { get; set; } = "";

    /// <summary>In order (Phase 1, Phase 2, ...).</summary>
    [Required, MinLength(1, ErrorMessage = "Add at least one phase."), MaxLength(12, ErrorMessage = "A league has at most 12 phases.")]
    public List<CreatePhaseRequest> Phases { get; set; } = [];
}

/// <summary>One phase of a new league: its points limit, how many rounds, and how its games score.</summary>
public class CreatePhaseRequest
{
    [Range(1, 10000, ErrorMessage = "The points limit is 1 to 10,000.")]
    public int PointsLimit { get; set; } = 2000;

    [Range(1, 100, ErrorMessage = "A phase has 1 to 100 rounds.")]
    public int Rounds { get; set; } = 4;

    [Range(0, 20, ErrorMessage = "Win points are 0 to 20.")]
    public int WinPoints { get; set; } = 3;

    [Range(0, 20, ErrorMessage = "Draw points are 0 to 20.")]
    public int DrawPoints { get; set; } = 2;

    [Range(0, 20, ErrorMessage = "Loss points are 0 to 20.")]
    public int LossPoints { get; set; } = 1;

    [Range(0, 20, ErrorMessage = "Paint points are 0 to 20.")]
    public int MaxPaintPoints { get; set; } = 3;

    [Range(1, 50, ErrorMessage = "The Elo K-factor is 1 to 50.")]
    public double EloKFactor { get; set; } = 10;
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
