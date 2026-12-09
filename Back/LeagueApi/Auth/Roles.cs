namespace LeagueApi.Auth;

/// <summary>Site-wide Identity roles. League roles (Player / Manager) live in LeagueMembers instead.</summary>
public static class Roles
{
    /// <summary>Can create leagues and invites for any league. The first registered user gets this role.</summary>
    public const string Admin = "Admin";
}
