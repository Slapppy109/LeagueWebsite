namespace LeagueApi.Data.Entities;

/// <summary>Players: one profile row per registered user (UserId is the ASP.NET Identity user id).</summary>
public class Player
{
    public int Id { get; set; }
    public string UserId { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Last sign-in (UTC), for the Admin page. Null until they sign in after migration 007.</summary>
    public DateTime? LastSignInAt { get; set; }
    /// <summary>Set when an admin deletes the account. The row stays, as "Deleted player", so history doesn't change.</summary>
    public DateTime? DeletedAt { get; set; }

    public ICollection<LeagueMember> Memberships { get; set; } = new List<LeagueMember>();
}
