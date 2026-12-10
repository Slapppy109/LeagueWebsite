namespace LeagueApi.Auth;

public static class RateLimitPolicies
{
    /// <summary>Applied to sign-in and register (see Program.cs).</summary>
    public const string Auth = "auth";

    /// <summary>The public invite preview on the sign-up page (see Program.cs).</summary>
    public const string InvitePreview = "invite-preview";
}
