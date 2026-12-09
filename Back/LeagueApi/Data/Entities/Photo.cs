namespace LeagueApi.Data.Entities;

/// <summary>Photos: metadata only. The image file is stored on disk as &lt;Id&gt;.jpg.</summary>
public class Photo
{
    /// <summary>EF Core generates the GUID when the photo is added.</summary>
    public Guid Id { get; set; }
    public int UploadedByPlayerId { get; set; }
    public long SizeBytes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? MatchId { get; set; }

    public Player UploadedBy { get; set; } = null!;
    public Match? Match { get; set; }
}
