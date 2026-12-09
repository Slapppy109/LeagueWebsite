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

    public ICollection<LeagueMember> Memberships { get; set; } = new List<LeagueMember>();
}
