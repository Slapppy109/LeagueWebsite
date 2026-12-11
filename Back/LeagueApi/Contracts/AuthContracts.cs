using System.ComponentModel.DataAnnotations;
using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

public class RegisterRequest
{
    [Required, StringLength(40)]
    public string InviteCode { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    /// <summary>Minimum length (10) is checked by Identity's password rules.</summary>
    [Required, StringLength(128)]
    public string Password { get; set; } = "";

    [Required, StringLength(40, MinimumLength = 2)]
    public string DisplayName { get; set; } = "";
}

public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";

    /// <summary>Keep the user signed in for 30 days (otherwise until the browser closes).</summary>
    public bool RememberMe { get; set; } = true;
}

public class ResetPasswordRequest
{
    [Required, StringLength(450)]
    public string UserId { get; set; } = "";

    [Required, StringLength(2000)]
    public string Token { get; set; } = "";

    /// <summary>Minimum length (10) is checked by Identity's password rules.</summary>
    [Required, StringLength(128)]
    public string Password { get; set; } = "";
}

public record PasswordResetDone(string Email);

/// <summary>The signed-in user, returned by /api/auth/me, login and register.</summary>
public record MeResponse(int PlayerId, string DisplayName, string Email, bool IsAdmin, List<MyLeague> Leagues);

public record MyLeague(int LeagueId, string Name, MemberRole Role);
